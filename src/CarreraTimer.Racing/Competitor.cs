namespace CarreraTimer.Racing;

/// <summary>Timing information for one player in a session.</summary>
public sealed class Competitor
{
    private const int FinishLine = 1;
    private const int MaximumSections = 3;
    private const int PreviousLapCount = 3;

    private readonly List<TimeSpan?> _laps = [];
    private readonly TimeSpan?[] _sections = new TimeSpan?[MaximumSections];
    private readonly TimeSpan?[] _sectionDifferences = new TimeSpan?[MaximumSections];
    private IReadOnlyList<TimeSpan>? _bestSections;
    private long? _lapStart;
    private bool _lapStartIsEstimated;
    private long _sectionStart;
    private bool _sectionsAreComplete;

    internal Competitor(int address, int gridPosition)
    {
        Address = address;
        GridPosition = gridPosition;
    }

    public int Address { get; }
    public int GridPosition { get; }
    public int Laps => _laps.Count;
    public TimeSpan? LastLap => _laps.Count > 0 ? _laps[^1] : null;
    public TimeSpan? BestLap { get; private set; }

    /// <summary>Up to 3 laps before the last one, newest first.</summary>
    public IReadOnlyList<TimeSpan?> PreviousLaps =>
        [.. _laps.AsEnumerable().Reverse().Skip(1).Take(PreviousLapCount)];

    /// <summary>Last lap compared with the best lap before it.</summary>
    public TimeSpan? LapDifference { get; private set; }

    /// <summary>Sections of the current lap compared with those of the best lap.</summary>
    public IReadOnlyList<TimeSpan?> SectionDifferences => _sectionDifferences;

    public int Fuel { get; internal set; }
    public bool IsInPit { get; internal set; }
    public int PitStops { get; internal set; }
    public bool IsFinished { get; internal set; }

    internal bool HasStartedLap => _lapStart is not null;
    internal int Sector { get; private set; }
    internal long LastPassedAt { get; private set; }
    internal long BestLapAt { get; private set; }

    internal void StartFirstLap(long timestamp, long lapStart, bool isEstimated)
    {
        _lapStartIsEstimated = isEstimated;
        StartLap(timestamp, lapStart);
    }

    internal void PassCheckLane(int sector, long timestamp)
    {
        // Sectors that repeat or are skipped mean that the lap has no comparable section times.
        if (sector == 2)
            Array.Clear(_sectionDifferences);
        _sectionsAreComplete &= sector == Sector + 1 && timestamp >= _sectionStart;
        if (_sectionsAreComplete)
            CompleteSection(sector - 2, timestamp);

        _sectionStart = timestamp;
        Sector = sector;
        LastPassedAt = timestamp;
    }

    internal CompletedLap CompleteLap(long timestamp)
    {
        TimeSpan? time = timestamp >= _lapStart ? TimeSpan.FromMilliseconds(timestamp - _lapStart.Value) : null;
        _laps.Add(time);
        LapDifference = time - BestLap;

        IReadOnlyList<TimeSpan>? sections = null;
        if (_sectionsAreComplete && Sector > FinishLine && time is not null)
        {
            CompleteSection(Sector - 1, timestamp);
            sections = [.. _sections.Take(Sector).Select(s => s!.Value)];
        }

        if (time < BestLap || (BestLap is null && time is not null))
        {
            BestLap = time;
            BestLapAt = timestamp;
            _bestSections = sections;
        }

        var lap = new CompletedLap(Address, Laps, time, _lapStartIsEstimated);
        _lapStartIsEstimated = false;
        StartLap(timestamp, timestamp);
        return lap;
    }

    private void StartLap(long timestamp, long lapStart)
    {
        _lapStart = lapStart;
        _sectionStart = lapStart;
        _sectionsAreComplete = true;
        Array.Clear(_sections);
        Sector = FinishLine;
        LastPassedAt = timestamp;
    }

    private void CompleteSection(int index, long timestamp)
    {
        var time = TimeSpan.FromMilliseconds(timestamp - _sectionStart);
        _sections[index] = time;
        _sectionDifferences[index] = index < _bestSections?.Count ? time - _bestSections[index] : null;
    }
}
