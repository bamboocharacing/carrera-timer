using CarreraTimer.ControlUnit;

namespace CarreraTimer.Racing.Tests;

public class SessionTests
{
    private readonly ManualTimeProvider _time = new();
    private readonly List<CompletedLap> _laps = [];
    private uint _clock = 1_000_000;

    [Fact]
    public void FirstCrossingStartsLapInTraining()
    {
        var session = StartTraining();

        Cross(session, 0);
        Assert.Equal(0, session.Competitors[0].Laps);
        Wait(5.5);
        Cross(session, 0);

        Assert.Equal(1, session.Competitors[0].Laps);
        Assert.Equal(Seconds(5.5), session.Competitors[0].LastLap);
        Assert.Equal([new CompletedLap(0, 1, Seconds(5.5), IsEstimated: false)], _laps);
    }

    [Fact]
    public void KeepsBestLapPreviousLapsAndDifference()
    {
        var session = StartTraining();
        var competitor = session.Competitors[0];

        Cross(session, 0);
        DriveLaps(session, 0, 6, 5);
        Assert.Equal(Seconds(-1), competitor.LapDifference);
        DriveLaps(session, 0, 5.2, 7, 5.5);

        Assert.Equal(Seconds(5), competitor.BestLap);
        Assert.Equal(Seconds(5.5), competitor.LastLap);
        Assert.Equal(Seconds(0.5), competitor.LapDifference);
        Assert.Equal([Seconds(7), Seconds(5.2), Seconds(5)], competitor.PreviousLaps);
    }

    [Fact]
    public void RepeatedAndForeignEventsAreIgnored()
    {
        var session = StartTraining();
        Cross(session, 0);
        Wait(5);
        Cross(session, 0);

        session.Process(Event(new TimerMessage(0, _clock, 1), isRepeat: true));
        Cross(session, 5);

        Assert.Single(_laps);
    }

    [Fact]
    public void CrossingsBeforeTheStartDoNotCount()
    {
        var session = CreateSession(SessionMode.Training, [0]);
        Status(session);
        Cross(session, 0);
        session.Arm();
        Wait(5);
        Cross(session, 0);

        Assert.Equal(0, session.Competitors[0].Laps);
    }

    [Fact]
    public void ClockResetCountsLapWithoutTime()
    {
        var session = StartTraining();
        Cross(session, 0);
        _clock = 0;
        Wait(3);
        Cross(session, 0);
        DriveLaps(session, 0, 5);

        Assert.Equal([null, Seconds(5)], _laps.Select(l => l.Time));
        Assert.Equal(Seconds(5), session.Competitors[0].BestLap);
    }

    [Fact]
    public void ComparesSectionsWithBestLap()
    {
        var session = StartTraining();
        var competitor = session.Competitors[0];
        Cross(session, 0);
        DriveSections(session, 1, 2, 3);
        Assert.Equal([null, null, null], competitor.SectionDifferences);

        DriveSections(session, 1.5, 1.8, 3.1);
        Assert.Equal([Seconds(0.5), Seconds(-0.2), Seconds(0.1)], competitor.SectionDifferences);

        Wait(0.9);
        Pass(session, 0, 2);
        Assert.Equal([Seconds(-0.1), null, null], competitor.SectionDifferences);
    }

    [Fact]
    public void MissedCrossingInvalidatesSections()
    {
        var session = StartTraining();
        var competitor = session.Competitors[0];
        Cross(session, 0);
        DriveSections(session, 1, 2, 3);

        // Second trip around the track without a registered crossing, such as through the pit lane.
        foreach (var sector in new[] { 2, 3, 2, 3 })
        {
            Wait(1);
            Pass(session, 0, sector);
        }

        Assert.Equal([null, null, null], competitor.SectionDifferences);
        Wait(1);
        Cross(session, 0);
        Assert.Equal(Seconds(5), competitor.LastLap);
        DriveSections(session, 1, 1, 1);
        Assert.Equal(3, competitor.Laps);
    }

    [Fact]
    public void TimeLimitLetsCurrentLapsFinish()
    {
        var session = StartTraining(limit: 10, grid: [0, 1, 2]);
        Cross(session, 0);
        Cross(session, 1);
        Wait(9);
        Assert.Equal(Seconds(1), session.Remaining);
        Wait(2);
        session.Tick();

        Assert.Equal(SessionState.Finishing, session.State);
        Assert.Equal(TimeSpan.Zero, session.Remaining);
        Assert.True(session.Competitors[2].IsFinished);
        Cross(session, 0);
        Assert.Equal(1, session.Competitors[0].Laps);
        Assert.Equal(SessionState.Finishing, session.State);
        Cross(session, 1);
        Assert.Equal(SessionState.Finished, session.State);

        Wait(5);
        Cross(session, 0);
        Assert.Equal(1, session.Competitors[0].Laps);
    }

    [Fact]
    public void QualificationIsOrderedByBestLap()
    {
        var session = StartTraining(SessionMode.Qualification, grid: [0, 1, 2, 3]);
        foreach (var address in new[] { 0, 1, 2 })
            Cross(session, address);
        Wait(5);
        Cross(session, 2);
        Wait(1);
        Cross(session, 0);
        Cross(session, 1);

        Assert.Equal([2, 0, 1, 3], Order(session));
    }

    [Fact]
    public void RaceStartsAtGreenLight()
    {
        var session = CreateSession(SessionMode.Race, [0], laps: 3);
        Status(session);
        session.Arm();
        Assert.Equal(SessionState.Starting, session.State);
        foreach (var light in new[] { 1, 2, 3, 4, 5, 6 })
        {
            Status(session, light);
            Assert.Equal(SessionState.Starting, session.State);
        }

        Status(session);
        Assert.Equal(SessionState.Running, session.State);
        Wait(0.5);
        Cross(session, 0);
        Assert.Equal(0, session.Competitors[0].Laps);
        Wait(5);
        Cross(session, 0);
        DriveLaps(session, 0, 5);

        Assert.Equal(
            [new CompletedLap(0, 1, Seconds(5.5), IsEstimated: true), new CompletedLap(0, 2, Seconds(5), IsEstimated: false)],
            _laps);
    }

    [Fact]
    public void RaceDoesNotStartWhenLightsAreSwitchedOffBeforeTheCountdown()
    {
        var session = CreateSession(SessionMode.Race, [0], laps: 3);
        session.Arm();
        Status(session, 1);
        Status(session, 0);

        Assert.Equal(SessionState.Starting, session.State);
    }

    [Fact]
    public void RaceEndsWithLeaderAndOthersFinishTheirLap()
    {
        var session = StartRace(laps: 2, 0, 1, 2);
        CrossAll(session, 0, 1, 2);
        Wait(5);
        CrossAll(session, 0, 1);
        Wait(5);
        Cross(session, 1);

        Assert.Equal(SessionState.Finishing, session.State);
        Assert.True(session.Competitors[1].IsFinished);
        Wait(1);
        Cross(session, 0);
        Wait(1);
        Cross(session, 2);

        Assert.Equal(SessionState.Finished, session.State);
        Assert.Equal([1, 0, 2], Order(session));
        Assert.Equal([2, 2, 1], session.GetStandings().Select(c => c.Laps));
    }

    [Fact]
    public void RaceOrderUsesLapsThenSectionsThenTime()
    {
        var session = StartRace(laps: 10, 0, 1, 2);
        Assert.Equal([0, 1, 2], Order(session));

        CrossAll(session, 2);
        Assert.Equal([2, 0, 1], Order(session));
        Wait(0.1);
        CrossAll(session, 1);
        Wait(0.1);
        CrossAll(session, 0);
        Assert.Equal([2, 1, 0], Order(session));

        Wait(1);
        Pass(session, 0, 2);
        Assert.Equal([0, 2, 1], Order(session));
        Wait(1);
        Cross(session, 1);
        Assert.Equal([1, 0, 2], Order(session));
    }

    [Fact]
    public void PauseFollowsStartLightsAndStopsTheClock()
    {
        var session = StartTraining(limit: 60);
        Wait(10);
        Status(session, 1);
        Assert.Equal(SessionState.Paused, session.State);
        Wait(100);
        Assert.Equal(Seconds(10), session.Elapsed);
        Status(session, 3);
        Status(session, 0);
        Wait(5);

        Assert.Equal(SessionState.Running, session.State);
        Assert.Equal(Seconds(15), session.Elapsed);
        Assert.Equal(Seconds(45), session.Remaining);
    }

    [Fact]
    public void TracksFuelAndPitStops()
    {
        var session = CreateSession(SessionMode.Training, [1]);
        Status(session, pitMask: 0b10);
        session.Arm();
        Status(session, pitMask: 0b10);
        Assert.Equal(0, session.Competitors[0].PitStops);
        Status(session);
        Status(session, pitMask: 0b10);
        Status(session, pitMask: 0b10);

        Assert.True(session.Competitors[0].IsInPit);
        Assert.Equal(1, session.Competitors[0].PitStops);
        Assert.Equal(1, session.Competitors[0].Fuel);
    }

    [Fact]
    public void EndKeepsStandings()
    {
        var session = StartRace(laps: 5, 0, 1);
        CrossAll(session, 1);
        session.End();
        Wait(5);
        Cross(session, 0);

        Assert.Equal(SessionState.Finished, session.State);
        Assert.Equal([1, 0], Order(session));
    }

    [Fact]
    public async Task RunsCompleteRaceOnSimulatedTrack()
    {
        var client = new ControlUnitClient(new SimulatedTransport(_time, cars: 3));
        var session = CreateSession(SessionMode.Race, [2, 0, 1], laps: 12);
        await client.ResetTimerAsync(default);
        await client.PressAsync(ControlUnitButton.StartEnter, default);
        session.Arm();
        await client.PressAsync(ControlUnitButton.StartEnter, default);

        for (var i = 0; i < 20_000 && session.State != SessionState.Finished; i++)
        {
            var received = await client.PollAsync(default);
            session.Process(new TrackEvent(received, _time.GetTimestamp()));
            if (received.Message is StatusMessage)
                _time.Advance(0.02);
        }

        Assert.Equal(SessionState.Finished, session.State);
        Assert.Equal(12, session.LeaderLaps);
        Assert.All(session.Competitors, c => Assert.InRange(c.PitStops, 2, 4));
        var first = _laps.Where(l => l.Number == 1).ToList();
        Assert.All(first, l => Assert.InRange(l.Time!.Value, Seconds(4.2), Seconds(5.6)));
        var laps = session.GetStandings().Select(c => c.Laps).ToList();
        Assert.Equal(laps.OrderDescending(), laps);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 0, 0)]
    [InlineData(5)]
    public void RejectsInvalidOptions(int laps, params int[] grid) =>
        Assert.Throws<ArgumentException>(() => CreateSession(SessionMode.Race, grid, laps: laps));

    private Session CreateSession(SessionMode mode, int[] grid, double? limit = null, int laps = 0)
    {
        var session = new Session(
            new SessionOptions
            {
                Mode = mode,
                Grid = grid,
                TimeLimit = limit is { } seconds ? Seconds(seconds) : null,
                LapCount = laps,
            },
            _time);
        session.LapCompleted += _laps.Add;
        return session;
    }

    private Session StartTraining(SessionMode mode = SessionMode.Training, double? limit = null, int[]? grid = null)
    {
        var session = CreateSession(mode, grid ?? [0], limit);
        Status(session);
        session.Arm();
        Assert.Equal(SessionState.Running, session.State);
        return session;
    }

    private Session StartRace(int laps, params int[] grid)
    {
        var session = CreateSession(SessionMode.Race, grid, laps: laps);
        session.Arm();
        Status(session, 6);
        Status(session);
        Assert.Equal(SessionState.Running, session.State);
        return session;
    }

    private void Wait(double seconds)
    {
        _time.Advance(seconds);
        _clock += (uint)Math.Round(seconds * 1000);
    }

    private void Cross(Session session, int address) => Pass(session, address, 1);

    private void CrossAll(Session session, params int[] addresses)
    {
        foreach (var address in addresses)
            Cross(session, address);
    }

    private void Pass(Session session, int address, int sector) =>
        session.Process(Event(new TimerMessage(address, _clock, sector)));

    private void DriveLaps(Session session, int address, params double[] times)
    {
        foreach (var time in times)
        {
            Wait(time);
            Cross(session, address);
        }
    }

    private void DriveSections(Session session, params double[] times)
    {
        for (var i = 0; i < times.Length; i++)
        {
            Wait(times[i]);
            Pass(session, 0, i == times.Length - 1 ? 1 : i + 2);
        }
    }

    private void Status(Session session, int light = 0, int pitMask = 0) => session.Process(Event(
        new StatusMessage([0, 1, 2, 3, 4, 5, 6, 7], light, ControlUnitModes.Fuel, pitMask, 8, [])));

    private TrackEvent Event(ControlUnitMessage message, bool isRepeat = false) =>
        new(new ReceivedMessage(message, [], isRepeat), _time.GetTimestamp());

    private static IEnumerable<int> Order(Session session) => session.GetStandings().Select(c => c.Address);

    private static TimeSpan Seconds(double seconds) => TimeSpan.FromMilliseconds(Math.Round(seconds * 1000));
}
