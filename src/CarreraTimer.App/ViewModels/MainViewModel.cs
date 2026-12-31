using System.Windows.Threading;
using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.ControlUnit;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CarreraTimer.App.ViewModels;

/// <summary>Navigates between the pages and shows the connection state.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly SetupViewModel _setup;

    public MainViewModel(AppServices services)
    {
        _services = services;
        _setup = new SetupViewModel(services, OpenTiming);
        CurrentPage = _setup;

        var dispatcher = Dispatcher.CurrentDispatcher;
        services.Connection.StateChanged += _ => dispatcher.BeginInvoke(UpdateConnection);
        UpdateConnection();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNavigationVisible))]
    public partial ObservableObject CurrentPage { get; private set; }

    [ObservableProperty]
    public partial string ConnectionText { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsConnected { get; private set; }

    public bool IsNavigationVisible => CurrentPage is not TimingViewModel;

    [RelayCommand]
    private void ShowSetup()
    {
        _setup.Refresh();
        CurrentPage = _setup;
    }

    [RelayCommand]
    private void ShowRecords() => CurrentPage = new RecordsViewModel(_services);

    [RelayCommand]
    private void ShowPlayers() => CurrentPage = new PlayersViewModel(_services.Database);

    [RelayCommand]
    private void ShowCars() => CurrentPage = new CarsViewModel(_services.Database);

    [RelayCommand]
    private void ShowTracks() => CurrentPage = new TracksViewModel(_services.Database);

    [RelayCommand]
    private void ShowSettings() => CurrentPage = new SettingsViewModel(_services, OnSettingsChanged);

    private void OpenTiming(SessionSetup setup) => CurrentPage = new TimingViewModel(_services, setup, OpenTiming, ShowSetup);

    // Creates the page again, so that all texts use the new language.
    private void OnSettingsChanged()
    {
        ShowSettings();
        UpdateConnection();
    }

    private void UpdateConnection()
    {
        IsConnected = _services.Connection.State == ConnectionState.Connected;
        ConnectionText = Localizer.Instance[
            _services.SimulateTrack ? "Connection_Simulated"
            : IsConnected ? "Connection_Connected"
            : "Connection_Searching"];
    }
}
