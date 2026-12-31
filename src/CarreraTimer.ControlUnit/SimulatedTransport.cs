using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

namespace CarreraTimer.ControlUnit;

/// <summary>
/// Simulates a Control Unit with up to six cars, Check Lanes, a pit lane and start lights, for use without hardware.
/// Whether a real Control Unit counts a pass through the pit lane is unknown. Here it does not.
/// </summary>
public sealed class SimulatedTransport : IControlUnitTransport
{
    private const int LapsBetweenStops = 5;
    private const int FullTank = 15;
    private const int FuelPerLap = 3;
    private const long PitDuration = 2000;
    private const long LightDuration = 600;
    private const int CountdownLights = 5;

    private readonly Channel<byte[]> _responses = Channel.CreateUnbounded<byte[]>();
    private readonly TimeProvider _timeProvider;
    private readonly Random _random = new(1);
    private readonly SimulatedCar[] _cars;
    private long _start;
    private long? _stoppedAt;
    private long? _countdownStart;

    public SimulatedTransport(TimeProvider timeProvider, int cars = 2)
    {
        _timeProvider = timeProvider;
        _cars = [.. Enumerable.Range(0, cars).Select(address => new SimulatedCar(address))];
        ResetTimer();
    }

    // Clock of the simulated Control Unit in milliseconds.
    private long Now => (long)_timeProvider.GetElapsedTime(_start).TotalMilliseconds;

    public Task SendAsync(byte[] frame, CancellationToken cancellationToken)
    {
        UpdateCountdown();
        switch ((char)frame[0])
        {
            case (char)FrameCodec.VersionCommand:
                Respond(FrameCodec.EncodeVersion("5337"));
                break;
            case (char)FrameCodec.PollCommand:
                Respond(NextPollResponse());
                break;
            case 'T':
                if (frame[1] - '0' == (int)ControlUnitButton.StartEnter)
                    PressStart();
                _responses.Writer.TryWrite(frame);
                break;
            case '=':
                ResetTimer();
                _responses.Writer.TryWrite(frame);
                break;
            case 'J':
                ApplySetting(frame);
                _responses.Writer.TryWrite(frame);
                break;
        }

        return Task.CompletedTask;
    }

    public ValueTask<byte[]> ReceiveAsync(CancellationToken cancellationToken) =>
        _responses.Reader.ReadAsync(cancellationToken);

    public bool TryReceive([NotNullWhen(true)] out byte[]? frame) => _responses.Reader.TryRead(out frame);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // Like the real device over Bluetooth: no command letter, but a trailing '$'.
    private void Respond(byte[] frame) => _responses.Writer.TryWrite([.. frame[1..], (byte)'$']);

    private void PressStart()
    {
        if (_stoppedAt is null)
            _stoppedAt = Now;
        else
            _countdownStart ??= Now;
    }

    private void UpdateCountdown()
    {
        if (_countdownStart + CountdownLights * LightDuration is not { } green || Now < green)
            return;

        foreach (var car in _cars)
            car.NextEvent += green - _stoppedAt!.Value;
        _stoppedAt = null;
        _countdownStart = null;
    }

    // Sets the clock to zero and places the cars just behind the finish line.
    private void ResetTimer()
    {
        _start = _timeProvider.GetTimestamp();
        if (_stoppedAt is not null)
            _stoppedAt = 0;
        _countdownStart = null;
        foreach (var car in _cars)
        {
            car.Sector = 0;
            car.Passes = 0;
            car.InPit = false;
            car.NextEvent = 300 + car.Address * 100;
        }
    }

    private void ApplySetting(byte[] frame)
    {
        var code = (frame[1] & 0x0F) | ((frame[2] & 0x0F) << 4);
        var value = frame[3] & 0x0F;
        if (_cars.FirstOrDefault(c => c.Address == code >> 5) is not { } car)
            return;

        switch (code & 0x1F)
        {
            case 0:
                car.Speed = value;
                break;
            case 2:
                car.Fuel = value;
                break;
        }
    }

    private byte[] NextPollResponse()
    {
        var now = Now;
        while (_stoppedAt is null && _cars.Where(c => c.NextEvent <= now).MinBy(c => c.NextEvent) is { } car)
        {
            if (Advance(car) is { } message)
                return FrameCodec.EncodeTimer(message);
        }

        var fuel = new int[8];
        var pitMask = 0;
        foreach (var car in _cars)
        {
            fuel[car.Address] = car.Fuel;
            if (car.InPit)
                pitMask |= 1 << car.Address;
        }

        var light = _countdownStart is { } start ? 2 + (int)((now - start) / LightDuration)
            : _stoppedAt is not null ? StartLights.Waiting
            : 0;
        return FrameCodec.EncodeStatus(new StatusMessage(
            fuel, light, ControlUnitModes.Fuel | ControlUnitModes.PitLane, pitMask, DisplayedDrivers: 8, Extra: []));
    }

    private TimerMessage? Advance(SimulatedCar car)
    {
        var time = car.NextEvent;
        if (car.InPit)
        {
            car.InPit = false;
            car.Fuel = FullTank;
            car.Sector = 1;
            car.NextEvent = time + SectorDuration(car);
            return null;
        }

        car.Sector = car.Sector % 3 + 1;
        if (car.Sector == 1 && ++car.Passes % LapsBetweenStops == 0)
        {
            car.InPit = true;
            car.NextEvent = time + PitDuration;
            return null;
        }

        if (car.Sector == 1)
            car.Fuel = Math.Max(0, car.Fuel - FuelPerLap);
        car.NextEvent = time + SectorDuration(car);
        return new TimerMessage(car.Address, (uint)time, car.Sector);
    }

    private long SectorDuration(SimulatedCar car) =>
        (long)((1500 + car.Address * 30 + _random.Next(-120, 120)) * (1 + (15 - car.Speed) * 0.04));

    private sealed class SimulatedCar(int address)
    {
        public int Address { get; } = address;
        public long NextEvent { get; set; }
        public int Sector { get; set; }
        public int Passes { get; set; }
        public int Speed { get; set; } = 15;
        public int Fuel { get; set; } = FullTank;
        public bool InPit { get; set; }
    }
}
