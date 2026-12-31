using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.Racing;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

/// <summary>One line of the ordered list of players.</summary>
public sealed partial class StandingRowViewModel(
    SessionEntry entry, Competitor competitor, SessionMode mode) : ObservableObject
{
    public SessionEntry Entry { get; } = entry;
    public Competitor Competitor { get; } = competitor;

    [ObservableProperty]
    public partial int Position { get; private set; }

    /// <summary>Completed laps in a race, otherwise the best lap.</summary>
    [ObservableProperty]
    public partial string Result { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsFinished { get; private set; }

    public void Refresh(int position)
    {
        Position = position;
        Result = mode == SessionMode.Race ? Competitor.Laps.ToString() : RaceText.LapTime(Competitor.BestLap);
        IsFinished = Competitor.IsFinished;
    }
}
