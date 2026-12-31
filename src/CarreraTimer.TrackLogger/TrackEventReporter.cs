using System.Globalization;
using CarreraTimer.ControlUnit;

namespace CarreraTimer.TrackLogger;

/// <summary>Turns Control Unit messages into log lines and keeps the totals for the summary.</summary>
internal sealed class TrackEventReporter(EventLog log)
{
    private const int FinishLine = 1;
    private static readonly TimeSpan ExtraOnlyInterval = TimeSpan.FromSeconds(1);

    private readonly CarTotals[] _cars = [.. Enumerable.Range(0, 8).Select(_ => new CarTotals())];
    private StatusMessage? _lastStatus;
    private DateTime _lastStatusTime;

    public void Report(ReceivedMessage received)
    {
        switch (received.Message)
        {
            case TimerMessage timer when received.IsRepeat:
                log.Write("REPEAT", $"{Name(timer.Address)}: sector {timer.Sector}, clock {timer.Timestamp}, not counted", received.Frame);
                break;
            case TimerMessage timer:
                ReportTimer(timer, received.Frame);
                break;
            case StatusMessage status:
                ReportStatus(status, received.Frame);
                break;
        }
    }

    /// <summary>
    /// Forgets the last crossings and status, because events may have been missed while disconnected.
    /// </summary>
    public void OnConnected()
    {
        _lastStatus = null;
        foreach (var car in _cars)
            car.LastCrossing = null;
    }

    public void WriteSummary()
    {
        for (var address = 0; address < _cars.Length; address++)
        {
            var car = _cars[address];
            if (car.Crossings == 0 && car.PitEntries == 0)
                continue;

            var best = car.BestLap is { } lap ? FormatTime(lap) : "none";
            log.Write("SUMMARY",
                $"{Name(address)}: {car.Crossings} finish line crossings, {car.Laps} timed laps, best {best}, " +
                $"{car.PitEntries} pit entries, {car.CrossingsInPit} crossings reported while in the pit");
        }
    }

    private void ReportTimer(TimerMessage timer, byte[] frame)
    {
        var name = Name(timer.Address);
        if (timer.Sector != FinishLine)
        {
            log.Write("SECTOR", $"{name}: sector {timer.Sector}, clock {timer.Timestamp}", frame);
            return;
        }

        var car = _cars[timer.Address];
        var inPit = _lastStatus?.IsInPit(timer.Address) == true;
        car.Crossings++;
        if (inPit)
            car.CrossingsInPit++;

        string result;
        if (car.LastCrossing is not { } last)
        {
            result = "first crossing";
        }
        else if (timer.Timestamp < last)
        {
            result = "first crossing after clock reset";
        }
        else
        {
            var lapTime = timer.Timestamp - last;
            car.Laps++;
            car.BestLap = Math.Min(car.BestLap ?? uint.MaxValue, lapTime);
            result = $"lap {car.Laps}, {FormatTime(lapTime)}";
        }

        car.LastCrossing = timer.Timestamp;
        log.Write("LAP", $"{name}: {result}, clock {timer.Timestamp}{(inPit ? ", in pit" : "")}", frame);
    }

    private void ReportStatus(StatusMessage status, byte[] frame)
    {
        var previous = _lastStatus;
        var changed = previous is null
            || !previous.Fuel.SequenceEqual(status.Fuel)
            || previous with { Fuel = status.Fuel, Extra = status.Extra } != status;

        // The meaning of the extra bytes is unknown. Limit them in case they change constantly.
        var extraChanged = previous is not null && !previous.Extra.SequenceEqual(status.Extra);
        if (!changed && !(extraChanged && DateTime.UtcNow - _lastStatusTime >= ExtraOnlyInterval))
            return;

        for (var address = 0; address < _cars.Length; address++)
        {
            var wasInPit = previous?.IsInPit(address) == true;
            if (wasInPit == status.IsInPit(address))
                continue;
            if (!wasInPit)
                _cars[address].PitEntries++;
            log.Write("PIT", $"{Name(address)}: {(wasInPit ? "out" : "in")}");
        }

        var extra = status.Extra.Count > 0 ? $", extra {string.Join(' ', status.Extra)}" : "";
        log.Write("STATUS",
            $"fuel {string.Join(' ', status.Fuel)}, start light {status.StartLight}, modes {status.Modes}, " +
            $"displayed drivers {status.DisplayedDrivers}{extra}",
            frame);
        _lastStatus = status;
        _lastStatusTime = DateTime.UtcNow;
    }

    private static string Name(int address) => address switch
    {
        6 => "Autonomous car",
        7 => "Pace car",
        _ => $"Controller {address + 1}",
    };

    private static string FormatTime(uint milliseconds) =>
        TimeSpan.FromMilliseconds(milliseconds).ToString(@"m\:ss\.fff", CultureInfo.InvariantCulture);

    private sealed class CarTotals
    {
        public uint? LastCrossing { get; set; }
        public uint? BestLap { get; set; }
        public int Crossings { get; set; }
        public int Laps { get; set; }
        public int PitEntries { get; set; }
        public int CrossingsInPit { get; set; }
    }
}
