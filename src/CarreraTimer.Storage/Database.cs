using System.Globalization;
using CarreraTimer.Racing;
using Microsoft.Data.Sqlite;

namespace CarreraTimer.Storage;

/// <summary>Stores all application data in one SQLite file. Not thread-safe.</summary>
public sealed class Database : IDisposable
{
    private const int SchemaVersion = 1;
    private readonly SqliteConnection _connection;

    public Database(string path)
    {
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true,
            Pooling = false,
        }.ToString());
        _connection.Open();
        try
        {
            CreateSchema();
        }
        catch
        {
            _connection.Dispose();
            throw;
        }
    }

    public void Dispose() => _connection.Dispose();

    public IReadOnlyList<Track> GetTracks() => Query(
        "SELECT Id, Name, Length, CheckLane1, CheckLane2 FROM Track ORDER BY Name COLLATE NOCASE",
        r => new Track(r.GetInt64(0), r.GetString(1), r.GetDouble(2), GetDouble(r, 3), GetDouble(r, 4)));

    public Track SaveTrack(Track track) => track with
    {
        Id = Save("Track", track.Id,
            ("Name", track.Name), ("Length", track.Length),
            ("CheckLane1", track.CheckLane1), ("CheckLane2", track.CheckLane2)),
    };

    /// <summary>Deletes a track with its lap records.</summary>
    public void DeleteTrack(long id) => Execute("DELETE FROM Track WHERE Id = $id", ("$id", id));

    public IReadOnlyList<Player> GetPlayers() => Query(
        "SELECT Id, Name, ShortName, LastColor, LastCarId FROM Player WHERE IsDeleted = 0 ORDER BY Name COLLATE NOCASE",
        r => new Player(
            r.GetInt64(0), r.GetString(1), r.GetString(2),
            !r.IsDBNull(3) && Enum.TryParse<ControllerColor>(r.GetString(3), out var color) ? color : null,
            r.IsDBNull(4) ? null : r.GetInt64(4)));

    public Player SavePlayer(Player player) => player with
    {
        Id = Save("Player", player.Id,
            ("Name", player.Name), ("ShortName", player.ShortName),
            ("LastColor", player.LastColor?.ToString()), ("LastCarId", player.LastCarId)),
    };

    /// <summary>Hides a player. The lap records are kept.</summary>
    public void DeletePlayer(long id) => Execute("UPDATE Player SET IsDeleted = 1 WHERE Id = $id", ("$id", id));

    public IReadOnlyList<Car> GetCars() => Query(
        "SELECT Id, Name, Scale FROM Car WHERE IsDeleted = 0 ORDER BY Name COLLATE NOCASE",
        r => new Car(r.GetInt64(0), r.GetString(1), r.GetInt32(2)));

    public Car SaveCar(Car car) => car with
    {
        Id = Save("Car", car.Id, ("Name", car.Name), ("Scale", car.Scale)),
    };

    /// <summary>Hides a car. The lap records are kept.</summary>
    public void DeleteCar(long id) => Execute("UPDATE Car SET IsDeleted = 1 WHERE Id = $id", ("$id", id));

    public CarSettings GetCarSettings(long playerId, long carId) => Query(
        "SELECT Speed, Brake, Fuel FROM CarSettings WHERE PlayerId = $player AND CarId = $car",
        r => new CarSettings(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2)),
        ("$player", playerId), ("$car", carId)).FirstOrDefault() ?? CarSettings.Default;

    public void SaveCarSettings(long playerId, long carId, CarSettings settings) => Execute(
        """
        INSERT INTO CarSettings (PlayerId, CarId, Speed, Brake, Fuel) VALUES ($player, $car, $speed, $brake, $fuel)
        ON CONFLICT (PlayerId, CarId) DO UPDATE SET Speed = excluded.Speed, Brake = excluded.Brake, Fuel = excluded.Fuel
        """,
        ("$player", playerId), ("$car", carId),
        ("$speed", settings.Speed), ("$brake", settings.Brake), ("$fuel", settings.Fuel));

    /// <summary>Returns the color of each controller, indexed by address.</summary>
    public IReadOnlyList<ControllerColor> GetControllerColors() => Query(
        "SELECT Color FROM Controller ORDER BY Address",
        r => Enum.Parse<ControllerColor>(r.GetString(0)));

    public void SaveControllerColors(IReadOnlyList<ControllerColor> colors)
    {
        if (colors.Count != 6 || colors.Distinct().Count() != colors.Count)
            throw new ArgumentException("Six different colors are required.", nameof(colors));

        using var transaction = _connection.BeginTransaction();
        for (var address = 0; address < colors.Count; address++)
        {
            Execute("UPDATE Controller SET Color = $color WHERE Address = $address",
                ("$color", colors[address].ToString()), ("$address", address));
        }

        transaction.Commit();
    }

    /// <summary>Returns the best lap of each player with each car on a track, fastest first.</summary>
    public IReadOnlyList<LapRecord> GetLapRecords(long trackId) => Query(
        """
        SELECT p.Id, p.Name, c.Name, r.Milliseconds, r.Mode, r.Date
        FROM LapRecord r JOIN Player p ON p.Id = r.PlayerId JOIN Car c ON c.Id = r.CarId
        WHERE r.TrackId = $track
        ORDER BY r.Milliseconds, r.Date
        """,
        r => new LapRecord(
            r.GetInt64(0), r.GetString(1), r.GetString(2),
            TimeSpan.FromMilliseconds(r.GetInt64(3)),
            Enum.Parse<SessionMode>(r.GetString(4)),
            DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture)),
        ("$track", trackId));

    /// <summary>Stores a lap if it is the best one of this player and car on the track.</summary>
    public LapRecordResult SaveLap(
        long trackId, long playerId, long carId, TimeSpan time, SessionMode mode, DateTimeOffset date)
    {
        var records = GetLapRecords(trackId);
        Execute(
            """
            INSERT INTO LapRecord (TrackId, PlayerId, CarId, Milliseconds, Mode, Date)
            VALUES ($track, $player, $car, $time, $mode, $date)
            ON CONFLICT (TrackId, PlayerId, CarId) DO UPDATE
            SET Milliseconds = excluded.Milliseconds, Mode = excluded.Mode, Date = excluded.Date
            WHERE excluded.Milliseconds < LapRecord.Milliseconds
            """,
            ("$track", trackId), ("$player", playerId), ("$car", carId),
            ("$time", (long)time.TotalMilliseconds), ("$mode", mode.ToString()),
            ("$date", date.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));

        if (records.All(r => time < r.Time))
            return LapRecordResult.TrackRecord;
        return records.Where(r => r.PlayerId == playerId).All(r => time < r.Time)
            ? LapRecordResult.PersonalBest
            : LapRecordResult.None;
    }

    public string? GetSetting(string key) =>
        Query("SELECT Value FROM Setting WHERE Key = $key", r => r.GetString(0), ("$key", key)).FirstOrDefault();

    public void SaveSetting(string key, string value) => Execute(
        "INSERT INTO Setting (Key, Value) VALUES ($key, $value) ON CONFLICT (Key) DO UPDATE SET Value = excluded.Value",
        ("$key", key), ("$value", value));

    private void CreateSchema()
    {
        var version = Query("PRAGMA user_version", r => r.GetInt32(0))[0];
        if (version > SchemaVersion)
            throw new InvalidOperationException("The database was created by a newer version of Carrera Timer.");
        if (version == SchemaVersion)
            return;

        using var transaction = _connection.BeginTransaction();
        Execute(
            $"""
            CREATE TABLE Track (
                Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, Length REAL NOT NULL, CheckLane1 REAL, CheckLane2 REAL);
            CREATE TABLE Car (
                Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, Scale INTEGER NOT NULL, IsDeleted INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE Player (
                Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, ShortName TEXT NOT NULL, LastColor TEXT,
                LastCarId INTEGER REFERENCES Car (Id), IsDeleted INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE CarSettings (
                PlayerId INTEGER NOT NULL REFERENCES Player (Id), CarId INTEGER NOT NULL REFERENCES Car (Id),
                Speed INTEGER NOT NULL, Brake INTEGER NOT NULL, Fuel INTEGER NOT NULL,
                PRIMARY KEY (PlayerId, CarId));
            CREATE TABLE LapRecord (
                TrackId INTEGER NOT NULL REFERENCES Track (Id) ON DELETE CASCADE,
                PlayerId INTEGER NOT NULL REFERENCES Player (Id), CarId INTEGER NOT NULL REFERENCES Car (Id),
                Milliseconds INTEGER NOT NULL, Mode TEXT NOT NULL, Date TEXT NOT NULL,
                PRIMARY KEY (TrackId, PlayerId, CarId));
            CREATE TABLE Controller (Address INTEGER PRIMARY KEY, Color TEXT NOT NULL);
            CREATE TABLE Setting (Key TEXT PRIMARY KEY, Value TEXT NOT NULL);
            INSERT INTO Controller (Address, Color)
            VALUES (0, 'Red'), (1, 'Blue'), (2, 'Yellow'), (3, 'Green'), (4, 'Orange'), (5, 'White');
            PRAGMA user_version = {SchemaVersion};
            """);
        transaction.Commit();
    }

    // Table and column names are constants in this class, never user input.
    private long Save(string table, long id, params (string Column, object? Value)[] values)
    {
        var parameters = values.Select(v => ("$" + v.Column, v.Value)).ToArray();
        if (id == 0)
        {
            var columns = string.Join(", ", values.Select(v => v.Column));
            var names = string.Join(", ", parameters.Select(p => p.Item1));
            return Query($"INSERT INTO {table} ({columns}) VALUES ({names}) RETURNING Id", r => r.GetInt64(0), parameters)[0];
        }

        var assignments = string.Join(", ", values.Select(v => $"{v.Column} = ${v.Column}"));
        Execute($"UPDATE {table} SET {assignments} WHERE Id = $Id", [.. parameters, ("$Id", id)]);
        return id;
    }

    private void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        command.ExecuteNonQuery();
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> read, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        using var reader = command.ExecuteReader();
        var results = new List<T>();
        while (reader.Read())
            results.Add(read(reader));
        return results;
    }

    private SqliteCommand CreateCommand(string sql, (string Name, object? Value)[] parameters)
    {
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private static double? GetDouble(SqliteDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : reader.GetDouble(index);
}
