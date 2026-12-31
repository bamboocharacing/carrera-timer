using System.IO;
using CarreraTimer.Bluetooth;
using CarreraTimer.ControlUnit;
using CarreraTimer.Storage;

namespace CarreraTimer.App.Services;

/// <summary>Services and settings shared by all pages.</summary>
public sealed class AppServices : IAsyncDisposable
{
    private const string LanguageKey = "Language";
    private const string LastPlayersKey = "LastPlayerIds";
    private const string LastTrackKey = "LastTrackId";
    private const string ScaleSpeedKey = "ScaleSpeed";
    private const string SimulateTrackKey = "SimulateTrack";

    // Read by the connection thread.
    private volatile bool _simulateTrack;

    /// <param name="simulateTrack">Uses the simulated track regardless of the saved setting.</param>
    public AppServices(string dataFolder, bool simulateTrack)
    {
        Directory.CreateDirectory(dataFolder);
        Database = new Database(Path.Combine(dataFolder, "CarreraTimer.db"));
        _simulateTrack = simulateTrack || Database.GetSetting(SimulateTrackKey) == bool.TrueString;
        Connection = new TrackConnection(ConnectAsync, TimeProvider.System);
    }

    public Database Database { get; }
    public TrackConnection Connection { get; }

    /// <summary>Player ids in the order of the last qualification.</summary>
    public IReadOnlyList<long> QualifyingOrder { get; set; } = [];

    public string? Language
    {
        get => Database.GetSetting(LanguageKey);
        set => Database.SaveSetting(LanguageKey, value!);
    }

    public long? LastTrackId
    {
        get => long.TryParse(Database.GetSetting(LastTrackKey), out var id) ? id : null;
        set => Database.SaveSetting(LastTrackKey, value.ToString()!);
    }

    /// <summary>Ids of the players on the session page, in their order.</summary>
    public IReadOnlyList<long> LastPlayerIds
    {
        get => [.. (Database.GetSetting(LastPlayersKey) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse)];
        set => Database.SaveSetting(LastPlayersKey, string.Join(',', value));
    }

    public bool ScaleSpeed
    {
        get => Database.GetSetting(ScaleSpeedKey) == bool.TrueString;
        set => Database.SaveSetting(ScaleSpeedKey, value.ToString());
    }

    public bool SimulateTrack
    {
        get => _simulateTrack;
        set
        {
            if (_simulateTrack == value)
                return;
            _simulateTrack = value;
            Database.SaveSetting(SimulateTrackKey, value.ToString());
            Connection.Reconnect();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Connection.DisposeAsync();
        Database.Dispose();
    }

    private async Task<IControlUnitTransport?> ConnectAsync(CancellationToken cancellationToken)
    {
        if (_simulateTrack)
            return new SimulatedTransport(TimeProvider.System, cars: 6);

        var controlUnit = await BluetoothControlUnitScanner.FindAsync(TimeSpan.FromSeconds(15), cancellationToken);
        return controlUnit is null ? null : await BluetoothTransport.ConnectAsync(controlUnit, cancellationToken);
    }
}
