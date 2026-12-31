using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.ControlUnit;
using CarreraTimer.Racing;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

/// <summary>Timing information of one player.</summary>
public sealed partial class TimingRowViewModel(
    SessionEntry entry, Competitor competitor, Track track, bool scaleSpeed) : ObservableObject
{
    private const int LowFuel = 3;
    private const int PreviousLapCount = 3;
    private const ControlUnitModes FuelModes =
        ControlUnitModes.Fuel | ControlUnitModes.RealFuel | ControlUnitModes.PitLane;

    public SessionEntry Entry { get; } = entry;
    public Competitor Competitor { get; } = competitor;

    [ObservableProperty]
    public partial int Laps { get; private set; }

    [ObservableProperty]
    public partial string LastLap { get; private set; } = RaceText.None;

    [ObservableProperty]
    public partial DifferenceText LapDifference { get; private set; } = new(null);

    [ObservableProperty]
    public partial string BestLap { get; private set; } = RaceText.None;

    [ObservableProperty]
    public partial string AverageSpeed { get; private set; } = RaceText.None;

    [ObservableProperty]
    public partial int Fuel { get; private set; }

    [ObservableProperty]
    public partial bool HasFuel { get; private set; }

    [ObservableProperty]
    public partial bool IsFuelLow { get; private set; }

    [ObservableProperty]
    public partial bool IsInPit { get; private set; }

    [ObservableProperty]
    public partial int PitStops { get; private set; }

    [ObservableProperty]
    public partial bool IsFinished { get; private set; }

    /// <summary>One line for each of the previous laps.</summary>
    [ObservableProperty]
    public partial string PreviousLaps { get; private set; } = "";

    public IReadOnlyList<SectionViewModel> Sections { get; } =
        [.. Enumerable.Range(0, track.SectionCount).Select(i => new SectionViewModel(i + 1))];

    public void Refresh(ControlUnitModes modes)
    {
        Laps = Competitor.Laps;
        LastLap = RaceText.LapTime(Competitor.LastLap);
        LapDifference = new DifferenceText(Competitor.LapDifference);
        BestLap = RaceText.LapTime(Competitor.BestLap);
        var previous = Competitor.PreviousLaps;
        PreviousLaps = string.Join('\n', Enumerable.Range(0, PreviousLapCount)
            .Select(i => i < previous.Count ? RaceText.LapTime(previous[i]) : RaceText.None));
        AverageSpeed = Competitor.LastLap is { TotalSeconds: > 0 } lap
            ? RaceText.Speed(track.Length / lap.TotalSeconds * 3.6 * (scaleSpeed ? Entry.Car.Scale : 1))
            : RaceText.None;
        foreach (var section in Sections)
            section.Difference = new DifferenceText(Competitor.SectionDifferences[section.Number - 1]);

        Fuel = Competitor.Fuel;
        HasFuel = (modes & FuelModes) != 0;
        IsFuelLow = HasFuel && Fuel <= LowFuel;
        IsInPit = Competitor.IsInPit;
        PitStops = Competitor.PitStops;
        IsFinished = Competitor.IsFinished;
    }
}

public sealed partial class SectionViewModel(int number) : ObservableObject
{
    public int Number { get; } = number;

    [ObservableProperty]
    public partial DifferenceText Difference { get; set; } = new(null);
}

/// <summary>A time difference as text, with the information needed to color it.</summary>
public sealed record DifferenceText(string Text, bool IsFaster, bool IsSlower)
{
    public DifferenceText(TimeSpan? difference)
        : this(RaceText.Difference(difference), difference < TimeSpan.Zero, difference > TimeSpan.Zero)
    {
    }
}
