using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.ControlUnit;
using CarreraTimer.Racing;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CarreraTimer.App.ViewModels;

/// <summary>Runs a session and shows its timing. All session logic runs on the UI thread.</summary>
public sealed partial class TimingViewModel : ObservableObject
{
    private const int LightCount = 5;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan LightTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan NotificationDuration = TimeSpan.FromSeconds(10);
    private const int MaximumNotifications = 3;

    private readonly AppServices _services;
    private readonly SessionSetup _setup;
    private readonly Action<SessionSetup> _restart;
    private readonly Action _close;
    private readonly Session _session;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer;

    public TimingViewModel(AppServices services, SessionSetup setup, Action<SessionSetup> restart, Action close)
    {
        _services = services;
        _setup = setup;
        _restart = restart;
        _close = close;
        _session = new Session(
            new SessionOptions
            {
                Mode = setup.Mode,
                Grid = [.. setup.Entries.Select(e => e.Address)],
                TimeLimit = setup.TimeLimit,
                LapCount = setup.LapCount,
            },
            TimeProvider.System);
        _session.LapCompleted += OnLapCompleted;

        Rows =
        [
            .. setup.Entries.Zip(_session.Competitors, (entry, competitor) =>
                new TimingRowViewModel(entry, competitor, setup.Track, services.ScaleSpeed)),
        ];
        Standings = new ObservableCollection<StandingRowViewModel>(
            Rows.Select(r => new StandingRowViewModel(r.Entry, r.Competitor, setup.Mode)));
        ShowTrackRecord();

        services.Connection.Received += OnReceived;
        services.Connection.StateChanged += OnConnectionChanged;
        _timer = new DispatcherTimer(RefreshInterval, DispatcherPriority.Normal, (_, _) => Refresh(), _dispatcher);
        Refresh();
        if (IsConnected)
            _ = ApplyCarSettingsAsync();
    }

    public string Title => $"{Localizer.Instance[$"SessionMode_{_setup.Mode}"]} · {_setup.Track.Name}";
    public bool HasSections => _setup.Track.SectionCount > 1;
    public IReadOnlyList<TimingRowViewModel> Rows { get; }
    public ObservableCollection<StandingRowViewModel> Standings { get; }
    public int RowSlots => Math.Max(4, Rows.Count);

    /// <summary>New records. Track records come first, then the newest.</summary>
    public ObservableCollection<RecordNotification> Notifications { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(PrimaryText), nameof(IsFinished))]
    [NotifyCanExecuteChangedFor(nameof(PrimaryCommand), nameof(EndCommand), nameof(AgainCommand))]
    public partial SessionState State { get; private set; }

    [ObservableProperty]
    public partial string ClockText { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<bool> Lights { get; private set; } = new bool[LightCount];

    [ObservableProperty]
    public partial string TrackRecordText { get; private set; } = RaceText.None;

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsConnected { get; private set; }

    public string StateText => Localizer.Instance[$"SessionState_{State}"];
    public bool IsFinished => State == SessionState.Finished;

    public string PrimaryText => Localizer.Instance[State switch
    {
        SessionState.Running => "Pause",
        SessionState.Paused => "Resume",
        _ => "Start",
    }];

    /// <summary>Starts, pauses or resumes the session.</summary>
    [RelayCommand(CanExecute = nameof(CanRunPrimary))]
    private async Task PrimaryAsync()
    {
        Message = "";
        try
        {
            switch (_session.State)
            {
                case SessionState.Ready:
                    await StartAsync();
                    break;
                case SessionState.Running:
                    await PressStartAsync();
                    break;
                case SessionState.Starting:
                case SessionState.Paused:
                    await RunCountdownAsync();
                    break;
            }
        }
        catch (IOException)
        {
            Message = Localizer.Instance["Error_NotConnected"];
        }
        catch (TimeoutException)
        {
            Message = Localizer.Instance["Error_NoAnswer"];
        }

        Refresh();
    }

    private bool CanRunPrimary() =>
        State is SessionState.Ready or SessionState.Starting or SessionState.Running or SessionState.Paused;

    [RelayCommand(CanExecute = nameof(CanEnd))]
    private void End()
    {
        _session.End();
        Refresh();
    }

    private bool CanEnd() => State is not (SessionState.Ready or SessionState.Finished);

    [RelayCommand(CanExecute = nameof(IsFinished))]
    private void Again()
    {
        Detach();
        _restart(_setup);
    }

    [RelayCommand]
    private void Back()
    {
        Detach();
        _close();
    }

    private async Task StartAsync()
    {
        await _services.Connection.ExecuteAsync(async (client, token) =>
        {
            await client.ResetTimerAsync(token);
            foreach (var entry in _setup.Entries)
                await client.SetFuelAsync(entry.Address, entry.Settings.Fuel, token);
        });
        _session.Arm();
        if (_session.State == SessionState.Starting)
            await RunCountdownAsync();
    }

    // The first press switches on the lights and stops the cars. The second one starts the countdown.
    private async Task RunCountdownAsync()
    {
        if (StartLights.IsCountdown(_session.StartLight))
            return;

        if (_session.StartLight != StartLights.Waiting)
        {
            await PressStartAsync();
            var waited = TimeSpan.Zero;
            while (_session.StartLight != StartLights.Waiting)
            {
                if (waited >= LightTimeout)
                    throw new TimeoutException();
                await Task.Delay(RefreshInterval);
                waited += RefreshInterval;
            }
        }

        await PressStartAsync();
    }

    private Task PressStartAsync() => _services.Connection.ExecuteAsync(
        (client, token) => client.PressAsync(ControlUnitButton.StartEnter, token));

    /// <summary>
    /// Sends the settings that the Control Unit may have lost. Fuel is only set before the start,
    /// because it would refuel the cars.
    /// </summary>
    private async Task ApplyCarSettingsAsync()
    {
        var setFuel = _session.State == SessionState.Ready;
        try
        {
            await _services.Connection.ExecuteAsync(async (client, token) =>
            {
                foreach (var entry in _setup.Entries)
                {
                    await client.SetSpeedAsync(entry.Address, entry.Settings.Speed, token);
                    await client.SetBrakeAsync(entry.Address, entry.Settings.Brake, token);
                    if (setFuel)
                        await client.SetFuelAsync(entry.Address, entry.Settings.Fuel, token);
                }
            });
        }
        catch (TimeoutException)
        {
            Message = Localizer.Instance["Error_NoAnswer"];
        }
        catch (IOException)
        {
            // The connection was lost again. The settings are sent after the next connection.
        }
    }

    // Called on the connection thread.
    private void OnReceived(TrackEvent trackEvent) => _dispatcher.BeginInvoke(() => _session.Process(trackEvent));

    // Called on the connection thread.
    private void OnConnectionChanged(ConnectionState state) => _dispatcher.BeginInvoke(() =>
    {
        Refresh();
        if (state == ConnectionState.Connected)
            _ = ApplyCarSettingsAsync();
    });

    private void OnLapCompleted(CompletedLap lap)
    {
        if (lap.Time is not { } time || lap.IsEstimated)
            return;

        var entry = _setup.Entries.First(e => e.Address == lap.Address);
        var result = _services.Database.SaveLap(
            _setup.Track.Id, entry.Player.Id, entry.Car.Id, time, _setup.Mode, DateTimeOffset.Now,
            _services.SimulateTrack);
        if (result == LapRecordResult.None)
            return;

        var isTrackRecord = result == LapRecordResult.TrackRecord;
        var text = Localizer.Instance.Format(
            isTrackRecord ? "NewTrackRecord" : "NewPersonalBest", entry.Player.Name, RaceText.LapTime(time));
        ShowNotification(new RecordNotification(text, isTrackRecord, lap.Address, DateTime.UtcNow + NotificationDuration));
        ShowTrackRecord();
    }

    private void ShowNotification(RecordNotification notification)
    {
        // A new record of a player replaces the previous one.
        RemoveNotifications(n => n.Address == notification.Address);
        // Track records come first, so that personal bests never push them out.
        Notifications.Insert(notification.IsTrackRecord ? 0 : Notifications.Count(n => n.IsTrackRecord), notification);
        if (Notifications.Count > MaximumNotifications)
            Notifications.RemoveAt(MaximumNotifications);
    }

    private void RemoveNotifications(Func<RecordNotification, bool> condition)
    {
        foreach (var notification in Notifications.Where(condition).ToList())
            Notifications.Remove(notification);
    }

    private void ShowTrackRecord()
    {
        if (_services.Database.GetLapRecords(_setup.Track.Id, _services.SimulateTrack).FirstOrDefault() is { } record)
            TrackRecordText = $"{RaceText.LapTime(record.Time)}  {record.PlayerName}";
    }

    private void Refresh()
    {
        _session.Tick();
        RemoveNotifications(n => n.ExpiresAt <= DateTime.UtcNow);
        if (_session.State == SessionState.Finished && State != SessionState.Finished
            && _setup.Mode == SessionMode.Qualification)
        {
            _services.QualifyingOrder =
                [.. _session.GetStandings().Select(c => _setup.Entries[c.GridPosition - 1].Player.Id)];
        }

        State = _session.State;
        IsConnected = _services.Connection.State == ConnectionState.Connected;
        ClockText = _setup.Mode == SessionMode.Race
            ? Localizer.Instance.Format("LapOf", Math.Min(_session.LeaderLaps + 1, _setup.LapCount), _setup.LapCount)
            : RaceText.Clock(_session.Remaining ?? _session.Elapsed);
        ShowLights();
        foreach (var row in Rows)
            row.Refresh(_session.Modes);
        RefreshStandings();
    }

    private void ShowLights()
    {
        var light = _session.StartLight;
        var count = StartLights.IsCountdown(light) ? light - 1 : StartLights.IsStopped(light) ? LightCount : 0;
        if (Lights.Count(isOn => isOn) != count)
            Lights = [.. Enumerable.Range(0, LightCount).Select(i => i < count)];
    }

    private void RefreshStandings()
    {
        var order = _session.GetStandings();
        for (var i = 0; i < order.Count; i++)
        {
            var current = i;
            while (Standings[current].Competitor != order[i])
                current++;
            if (current != i)
                Standings.Move(current, i);
            Standings[i].Refresh(i + 1);
        }
    }

    private void Detach()
    {
        _timer.Stop();
        _services.Connection.Received -= OnReceived;
        _services.Connection.StateChanged -= OnConnectionChanged;
    }
}

/// <param name="Address">Controller of the player.</param>
public sealed record RecordNotification(string Text, bool IsTrackRecord, int Address, DateTime ExpiresAt);
