using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

public sealed partial class RecordsViewModel : ObservableObject
{
    private readonly Database _database;

    public RecordsViewModel(AppServices services)
    {
        _database = services.Database;
        Tracks = _database.GetTracks();
        SelectedTrack = Tracks.FirstOrDefault(t => t.Id == services.LastTrackId) ?? Tracks.FirstOrDefault();
    }

    public IReadOnlyList<Track> Tracks { get; }

    [ObservableProperty]
    public partial Track? SelectedTrack { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<RecordRow> Records { get; private set; } = [];

    public bool IsEmpty => Records.Count == 0;

    partial void OnSelectedTrackChanged(Track? value) => Records = value is null
        ? []
        :
        [
            .. _database.GetLapRecords(value.Id).Select((r, index) => new RecordRow(
                index + 1, r.PlayerName, r.CarName, RaceText.LapTime(r.Time),
                Localizer.Instance[$"SessionMode_{r.Mode}"],
                r.Date.ToLocalTime().ToString("g", Localizer.Instance.Culture))),
        ];
}

public sealed record RecordRow(int Position, string Player, string Car, string Time, string Mode, string Date);
