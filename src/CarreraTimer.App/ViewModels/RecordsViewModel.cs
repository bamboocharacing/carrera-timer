using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CarreraTimer.App.ViewModels;

public sealed partial class RecordsViewModel : ObservableObject
{
    private readonly Database _database;

    public RecordsViewModel(AppServices services)
    {
        _database = services.Database;
        IsSimulated = services.SimulateTrack;
        Tracks = _database.GetTracks();
        SelectedTrack = Tracks.FirstOrDefault(t => t.Id == services.LastTrackId) ?? Tracks.FirstOrDefault();
    }

    public IReadOnlyList<Track> Tracks { get; }

    /// <summary>The records of the simulated track are shown while it is in use.</summary>
    public bool IsSimulated { get; }

    [ObservableProperty]
    public partial Track? SelectedTrack { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyCanExecuteChangedFor(nameof(DeleteAllCommand))]
    public partial IReadOnlyList<RecordRow> Records { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial RecordRow? SelectedRecord { get; set; }

    public bool IsEmpty => Records.Count == 0;

    private bool HasRecords => !IsEmpty;
    private bool HasSelection => SelectedRecord is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete()
    {
        if (SelectedRecord is not { } record
            || !Dialogs.Confirm(Localizer.Instance.Format("Confirm_DeleteRecord", record.Time, record.Player, record.Car)))
            return;

        _database.DeleteLap(record.LapId);
        LoadRecords();
    }

    [RelayCommand(CanExecute = nameof(HasRecords))]
    private void DeleteAll()
    {
        if (SelectedTrack is not { } track
            || !Dialogs.Confirm(Localizer.Instance.Format(
                IsSimulated ? "Confirm_DeleteAllSimulatedRecords" : "Confirm_DeleteAllRecords", track.Name)))
            return;

        _database.DeleteLaps(track.Id, IsSimulated);
        LoadRecords();
    }

    partial void OnSelectedTrackChanged(Track? value) => LoadRecords();

    private void LoadRecords() => Records = SelectedTrack is not { } track
        ? []
        :
        [
            .. _database.GetLapRecords(track.Id, IsSimulated).Select((r, index) => new RecordRow(
                r.LapId, index + 1, r.PlayerName, r.CarName.Length > 0 ? r.CarName : Localizer.Instance["DefaultCar"],
                RaceText.LapTime(r.Time),
                Localizer.Instance[$"SessionMode_{r.Mode}"],
                r.Date.ToLocalTime().ToString("g", Localizer.Instance.Culture))),
        ];
}

public sealed record RecordRow(
    long LapId, int Position, string Player, string Car, string Time, string Mode, string Date);
