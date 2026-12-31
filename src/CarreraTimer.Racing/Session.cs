using CarreraTimer.ControlUnit;

namespace CarreraTimer.Racing;

/// <summary>
/// Applies the rules of a training, qualification or race to the messages of the Control Unit.
/// The start lights control the session, so it also follows the START button on the Control Unit.
/// Not thread-safe.
/// </summary>
public sealed class Session
{
    private const int FinishLine = 1;

    private readonly TimeProvider _timeProvider;
    private readonly List<Competitor> _competitors;
    private int _startLight;
    private long? _firstGreenAt;
    private long _runningSince;
    private TimeSpan _elapsedBefore;
    private long? _raceStart;

    public Session(SessionOptions options, TimeProvider timeProvider)
    {
        if (options.Mode == SessionMode.Race && options.LapCount < 1)
            throw new ArgumentException("A race needs at least one lap.", nameof(options));
        if (options.Grid.Count == 0 || options.Grid.Distinct().Count() != options.Grid.Count)
            throw new ArgumentException("The grid must contain different controller addresses.", nameof(options));

        Options = options;
        _timeProvider = timeProvider;
        _competitors = [.. options.Grid.Select((address, index) => new Competitor(address, index + 1))];
    }

    public event Action<CompletedLap>? LapCompleted;

    public SessionOptions Options { get; }
    public SessionState State { get; private set; } = SessionState.Ready;
    public ControlUnitModes Modes { get; private set; }
    public int StartLight => _startLight;

    /// <summary>Players in starting order.</summary>
    public IReadOnlyList<Competitor> Competitors => _competitors;

    /// <summary>Running time without pauses.</summary>
    public TimeSpan Elapsed => ElapsedAt(_timeProvider.GetTimestamp());

    /// <summary>Time left in training or qualification, or null without a limit.</summary>
    public TimeSpan? Remaining =>
        TimeLimit is not { } limit ? null
        : State is SessionState.Finishing or SessionState.Finished || Elapsed > limit ? TimeSpan.Zero
        : limit - Elapsed;

    /// <summary>Highest number of completed laps.</summary>
    public int LeaderLaps => _competitors.Max(c => c.Laps);

    private TimeSpan? TimeLimit => Options.Mode == SessionMode.Race ? null : Options.TimeLimit;

    private bool IsActive => State is SessionState.Running or SessionState.Paused or SessionState.Finishing;

    /// <summary>Players by placement in a race, otherwise by best lap.</summary>
    public IReadOnlyList<Competitor> GetStandings() => Options.Mode == SessionMode.Race
        ?
        [
            .. _competitors
                .OrderByDescending(c => c.HasStartedLap)
                .ThenByDescending(c => c.Laps)
                .ThenByDescending(c => c.Sector)
                .ThenBy(c => c.LastPassedAt)
                .ThenBy(c => c.GridPosition),
        ]
        :
        [
            .. _competitors
                .OrderBy(c => c.BestLap ?? TimeSpan.MaxValue)
                .ThenBy(c => c.BestLapAt)
                .ThenBy(c => c.GridPosition),
        ];

    /// <summary>
    /// Gets the session ready to start. Training and qualification start immediately if the cars can already drive.
    /// Otherwise the session starts at the next green light.
    /// </summary>
    public void Arm()
    {
        if (State != SessionState.Ready)
            return;

        if (Options.Mode != SessionMode.Race && !StartLights.IsStopped(_startLight))
            Run(_timeProvider.GetTimestamp());
        else
            State = SessionState.Starting;
    }

    /// <summary>Ends the session with the current standings.</summary>
    public void End()
    {
        if (State == SessionState.Finished)
            return;

        StopClock(_timeProvider.GetTimestamp());
        State = SessionState.Finished;
    }

    /// <summary>Checks the time limit. Call this regularly.</summary>
    public void Tick() => CheckTimeLimit(_timeProvider.GetTimestamp());

    public void Process(TrackEvent trackEvent)
    {
        CheckTimeLimit(trackEvent.ReceivedAt);
        switch (trackEvent.Received.Message)
        {
            case StatusMessage status:
                ProcessStatus(status, trackEvent.ReceivedAt);
                break;
            case TimerMessage timer when !trackEvent.Received.IsRepeat && IsActive:
                ProcessTimer(timer, trackEvent.ReceivedAt);
                break;
        }
    }

    private void ProcessStatus(StatusMessage status, long receivedAt)
    {
        Modes = status.Modes;
        foreach (var competitor in _competitors)
        {
            var isInPit = status.IsInPit(competitor.Address);
            if (IsActive && isInPit && !competitor.IsInPit && !competitor.IsFinished)
                competitor.PitStops++;
            competitor.IsInPit = isInPit;
            competitor.Fuel = status.Fuel[competitor.Address];
        }

        var previousLight = _startLight;
        _startLight = status.StartLight;
        var isStopped = StartLights.IsStopped(_startLight);
        switch (State)
        {
            case SessionState.Starting when !isStopped && StartLights.IsCountdown(previousLight):
            case SessionState.Paused when !isStopped:
                Run(receivedAt);
                break;
            case SessionState.Running when isStopped:
                StopClock(receivedAt);
                State = SessionState.Paused;
                break;
        }
    }

    private void ProcessTimer(TimerMessage timer, long receivedAt)
    {
        if (_competitors.Find(c => c.Address == timer.Address) is not { IsFinished: false } competitor)
            return;

        if (timer.Sector != FinishLine)
        {
            if (competitor.HasStartedLap)
                competitor.PassCheckLane(timer.Sector, timer.Timestamp);
            return;
        }

        if (competitor.HasStartedLap)
            CompleteLap(competitor, timer.Timestamp);
        else if (Options.Mode == SessionMode.Race)
            competitor.StartFirstLap(timer.Timestamp, GetRaceStart(timer.Timestamp, receivedAt), isEstimated: true);
        else
            competitor.StartFirstLap(timer.Timestamp, timer.Timestamp, isEstimated: false);

        if (State == SessionState.Finishing)
        {
            competitor.IsFinished = true;
            FinishIfComplete();
        }
    }

    private void CompleteLap(Competitor competitor, long timestamp)
    {
        var lap = competitor.CompleteLap(timestamp);
        if (Options.Mode == SessionMode.Race && competitor.Laps >= Options.LapCount && State != SessionState.Finishing)
        {
            StopClock(_timeProvider.GetTimestamp());
            State = SessionState.Finishing;
        }

        LapCompleted?.Invoke(lap);
    }

    /// <summary>
    /// The Control Unit does not timestamp the green light. This converts the moment it was seen
    /// to the Control Unit clock, using the first crossing after it.
    /// </summary>
    private long GetRaceStart(long timestamp, long receivedAt) => _raceStart ??=
        timestamp - (long)_timeProvider.GetElapsedTime(_firstGreenAt!.Value, receivedAt).TotalMilliseconds;

    private void Run(long timestamp)
    {
        _firstGreenAt ??= timestamp;
        _runningSince = timestamp;
        State = SessionState.Running;
    }

    private void StopClock(long timestamp)
    {
        if (State == SessionState.Running)
            _elapsedBefore = ElapsedAt(timestamp);
    }

    private TimeSpan ElapsedAt(long timestamp) => State == SessionState.Running
        ? _elapsedBefore + _timeProvider.GetElapsedTime(_runningSince, timestamp)
        : _elapsedBefore;

    private void CheckTimeLimit(long timestamp)
    {
        if (State != SessionState.Running || TimeLimit is not { } limit || ElapsedAt(timestamp) < limit)
            return;

        StopClock(timestamp);
        State = SessionState.Finishing;
        foreach (var competitor in _competitors.Where(c => !c.HasStartedLap))
            competitor.IsFinished = true;
        FinishIfComplete();
    }

    private void FinishIfComplete()
    {
        if (_competitors.TrueForAll(c => c.IsFinished))
            State = SessionState.Finished;
    }
}
