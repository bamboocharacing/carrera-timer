using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

namespace CarreraTimer.ControlUnit;

/// <summary>
/// Simulates a Control Unit with two cars, Check Lanes and a pit lane, for use without hardware.
/// Whether a real Control Unit counts a pass through the pit lane is unknown. Here it does not.
/// </summary>
public sealed class SimulatedTransport(TimeProvider timeProvider) : IControlUnitTransport
{
    private const int LapsBetweenStops = 5;
    private const int FullTank = 15;
    private const int FuelPerLap = 2;
    private static readonly TimeSpan PitDuration = TimeSpan.FromSeconds(2);

    private readonly Channel<byte[]> _responses = Channel.CreateUnbounded<byte[]>();
    private readonly long _start = timeProvider.GetTimestamp();
    private readonly Random _random = new(1);
    private readonly SimulatedCar[] _cars =
    [
        new(Address: 0, SectorTime: 900) { NextEvent = 900 },
        new(Address: 1, SectorTime: 1000) { NextEvent = 1000 },
    ];

    public Task SendAsync(byte[] frame, CancellationToken cancellationToken)
    {
        switch (frame[0])
        {
            case FrameCodec.VersionCommand:
                Respond(FrameCodec.EncodeVersion("5337"));
                break;
            case FrameCodec.PollCommand:
                Respond(NextPollResponse());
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

    private byte[] NextPollResponse()
    {
        var now = (long)timeProvider.GetElapsedTime(_start).TotalMilliseconds;
        while (_cars.Where(c => c.NextEvent <= now).MinBy(c => c.NextEvent) is { } car)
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

        return FrameCodec.EncodeStatus(new StatusMessage(
            fuel, StartLight: 0, ControlUnitModes.Fuel | ControlUnitModes.PitLane, pitMask, DisplayedDrivers: 8, Extra: []));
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
            car.NextEvent = time + (long)PitDuration.TotalMilliseconds;
            return null;
        }

        if (car.Sector == 1)
            car.Fuel = Math.Max(0, car.Fuel - FuelPerLap);
        car.NextEvent = time + SectorDuration(car);
        return new TimerMessage(car.Address, (uint)time, car.Sector);
    }

    private long SectorDuration(SimulatedCar car) => car.SectorTime + _random.Next(-80, 80);

    private sealed record SimulatedCar(int Address, int SectorTime)
    {
        public long NextEvent { get; set; }
        public int Sector { get; set; }
        public int Passes { get; set; }
        public int Fuel { get; set; } = FullTank;
        public bool InPit { get; set; }
    }
}
