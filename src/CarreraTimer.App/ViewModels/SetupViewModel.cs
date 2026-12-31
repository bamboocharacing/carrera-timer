using System.Collections.ObjectModel;
using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.Racing;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CarreraTimer.App.ViewModels;

/// <summary>Chooses the track, mode and participants of the next session.</summary>
public sealed partial class SetupViewModel : ObservableObject
{
    private const int MaximumParticipants = 6;
    private const int MaximumNumber = 999;

    private readonly AppServices _services;
    private readonly Action<SessionSetup> _openTiming;

    public SetupViewModel(AppServices services, Action<SessionSetup> openTiming)
    {
        _services = services;
        _openTiming = openTiming;
        Refresh();
        RestoreParticipants();
    }

    public IReadOnlyList<SessionMode> Modes { get; } = Enum.GetValues<SessionMode>();
    public ObservableCollection<ParticipantViewModel> Participants { get; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Track> Tracks { get; private set; } = [];

    [ObservableProperty]
    public partial Track? SelectedTrack { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRace), nameof(CanUseQualifyingOrder))]
    public partial SessionMode Mode { get; set; }

    [ObservableProperty]
    public partial bool HasTimeLimit { get; set; }

    [ObservableProperty]
    public partial string TimeLimit { get; set; } = "5";

    [ObservableProperty]
    public partial string LapCount { get; set; } = "20";

    [ObservableProperty]
    public partial bool UseQualifyingOrder { get; set; } = true;

    [ObservableProperty]
    public partial IReadOnlyList<Player> AvailablePlayers { get; private set; } = [];

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    public bool IsRace => Mode == SessionMode.Race;
    public bool CanUseQualifyingOrder => IsRace && _services.QualifyingOrder.Count > 0;

    /// <summary>Loads the data again after it may have been changed on other pages.</summary>
    public void Refresh()
    {
        Message = "";
        Tracks = _services.Database.GetTracks();
        SelectedTrack = Tracks.FirstOrDefault(t => t.Id == (SelectedTrack?.Id ?? _services.LastTrackId))
            ?? Tracks.FirstOrDefault();

        var players = _services.Database.GetPlayers();
        var cars = LoadCars();
        var colors = _services.Database.GetControllerColors();
        foreach (var participant in Participants.ToList())
        {
            if (players.FirstOrDefault(p => p.Id == participant.Player.Id) is { } player)
                participant.Update(player, cars, colors);
            else
                Participants.Remove(participant);
        }

        UpdateAvailablePlayers(players);
        OnPropertyChanged(nameof(CanUseQualifyingOrder));
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add(Player player)
    {
        AddParticipant(player);
        SaveParticipants();
    }

    private void AddParticipant(Player player)
    {
        var database = _services.Database;
        var participant = new ParticipantViewModel(database, player, LoadCars(), database.GetControllerColors());

        // The last used color and car are only suggested if nobody else has them already. Everyone can use the default car.
        if (Participants.Any(p => p.Color == participant.Color))
            participant.Color = null;
        if (Participants.Any(p => p.Car?.Id == participant.Car?.Id))
            participant.Car = participant.Cars[0];
        Participants.Add(participant);
        UpdateAvailablePlayers(database.GetPlayers());
    }

    // Players who were deleted in the meantime are left out.
    private void RestoreParticipants()
    {
        var players = _services.Database.GetPlayers();
        foreach (var id in _services.LastPlayerIds)
        {
            if (players.FirstOrDefault(p => p.Id == id) is { } player)
                AddParticipant(player);
        }
    }

    private void SaveParticipants() => _services.LastPlayerIds = [.. Participants.Select(p => p.Player.Id)];

    private bool CanAdd(Player player) => Participants.Count < MaximumParticipants;

    [RelayCommand]
    private void Remove(ParticipantViewModel participant)
    {
        Participants.Remove(participant);
        UpdateAvailablePlayers(_services.Database.GetPlayers());
        SaveParticipants();
    }

    [RelayCommand]
    private void OpenTiming()
    {
        var (setup, error) = CreateSetup();
        if (setup is null)
        {
            Message = Localizer.Instance[error!];
            return;
        }

        Message = "";
        _services.LastTrackId = setup.Track.Id;
        foreach (var entry in setup.Entries)
        {
            _services.Database.SavePlayer(entry.Player with { LastColor = entry.Color, LastCarId = entry.Car.Id });
            _services.Database.SaveCarSettings(entry.Player.Id, entry.Car.Id, entry.Settings);
        }

        _openTiming(setup);
    }

    private (SessionSetup? Setup, string? Error) CreateSetup()
    {
        if (SelectedTrack is not { } track)
            return (null, "Error_NoTrack");
        if (Participants.Count == 0)
            return (null, "Error_NoParticipants");
        if (Participants.Any(p => p.Color is null))
            return (null, "Error_NoColor");
        if (Participants.DistinctBy(p => p.Color).Count() != Participants.Count)
            return (null, "Error_SameColor");
        var ownCars = Participants.Where(p => p.Car != p.Cars[0]).ToList();
        if (ownCars.DistinctBy(p => p.Car.Id).Count() != ownCars.Count)
            return (null, "Error_SameCar");

        var minutes = 0;
        if (!IsRace && HasTimeLimit && !TryParseNumber(TimeLimit, out minutes))
            return (null, "Error_TimeLimit");
        var laps = 0;
        if (IsRace && !TryParseNumber(LapCount, out laps))
            return (null, "Error_LapCount");

        var colors = _services.Database.GetControllerColors().ToList();
        IEnumerable<ParticipantViewModel> order = Participants;
        if (CanUseQualifyingOrder && UseQualifyingOrder)
        {
            var qualifying = _services.QualifyingOrder.ToList();
            order = Participants.OrderBy(p => qualifying.IndexOf(p.Player.Id) is >= 0 and var index ? index : int.MaxValue);
        }

        var entries = order
            .Select(p => new SessionEntry(
                p.Player, p.Car, p.Color!.Value, colors.IndexOf(p.Color.Value), new CarSettings(p.Speed, p.Brake, p.Fuel)))
            .ToList();
        return (new SessionSetup(track, Mode, minutes > 0 ? TimeSpan.FromMinutes(minutes) : null, laps, entries), null);
    }

    /// <summary>Returns the default car followed by all others.</summary>
    private IReadOnlyList<Car> LoadCars() =>
    [
        _services.Database.GetDefaultCar() with { Name = Localizer.Instance["DefaultCar"] },
        .. _services.Database.GetCars(),
    ];

    private void UpdateAvailablePlayers(IReadOnlyList<Player> players)
    {
        AvailablePlayers = [.. players.Where(p => Participants.All(x => x.Player.Id != p.Id))];
        AddCommand.NotifyCanExecuteChanged();
    }

    private static bool TryParseNumber(string text, out int number) =>
        int.TryParse(text.Trim(), out number) && number is >= 1 and <= MaximumNumber;
}
