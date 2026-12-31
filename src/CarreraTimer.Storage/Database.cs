using System.Globalization;
using CarreraTimer.Racing;
using Microsoft.Data.Sqlite;

namespace CarreraTimer.Storage;

/// <summary>Stores all application data in one SQLite file. Not thread-safe.</summary>
public sealed class Database : IDisposable
{
    /// <summary>
    /// Each entry updates the schema by one version. Never change an entry that has been released. Add a new one instead.
    /// </summary>
    private static readonly string[] SchemaUpdates =
    [
        """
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
        """,

        // Adds the default car and separate records for the simulated track.
        """
        ALTER TABLE Car ADD COLUMN IsDefault INTEGER NOT NULL DEFAULT 0;
        INSERT INTO Car (Name, Scale, IsDefault) VALUES ('', 32, 1);
        CREATE TABLE NewLapRecord (
            TrackId INTEGER NOT NULL REFERENCES Track (Id) ON DELETE CASCADE,
            PlayerId INTEGER NOT NULL REFERENCES Player (Id), CarId INTEGER NOT NULL REFERENCES Car (Id),
            IsSimulated INTEGER NOT NULL,
            Milliseconds INTEGER NOT NULL, Mode TEXT NOT NULL, Date TEXT NOT NULL,
            PRIMARY KEY (TrackId, PlayerId, CarId, IsSimulated));
        INSERT INTO NewLapRecord (TrackId, PlayerId, CarId, IsSimulated, Milliseconds, Mode, Date)
        SELECT TrackId, PlayerId, CarId, 0, Milliseconds, Mode, Date FROM LapRecord;
        DROP TABLE LapRecord;
        ALTER TABLE NewLapRecord RENAME TO LapRecord;
        """,

        // Keeps all laps instead of only the best ones, so that a wrong record can be deleted.
        """
        CREATE TABLE Lap (
            Id INTEGER PRIMARY KEY,
            TrackId INTEGER NOT NULL REFERENCES Track (Id) ON DELETE CASCADE,
            PlayerId INTEGER NOT NULL REFERENCES Player (Id), CarId INTEGER NOT NULL REFERENCES Car (Id),
            IsSimulated INTEGER NOT NULL,
            Milliseconds INTEGER NOT NULL, Mode TEXT NOT NULL, Date TEXT NOT NULL);
        CREATE INDEX LapByTime ON Lap (TrackId, IsSimulated, PlayerId, CarId, Milliseconds);
        INSERT INTO Lap (TrackId, PlayerId, CarId, IsSimulated, Milliseconds, Mode, Date)
        SELECT TrackId, PlayerId, CarId, IsSimulated, Milliseconds, Mode, Date FROM LapRecord;
        DROP TABLE LapRecord;
        """,
    ];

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
            UpdateSchema();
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

    /// <summary>Returns all cars except the default car.</summary>
    public IReadOnlyList<Car> GetCars() => Query(
        "SELECT Id, Name, Scale FROM Car WHERE IsDeleted = 0 AND IsDefault = 0 ORDER BY Name COLLATE NOCASE",
        r => new Car(r.GetInt64(0), r.GetString(1), r.GetInt32(2)));

    /// <summary>Returns the built-in car for players who do not select one.</summary>
    public Car GetDefaultCar() => Query(
        "SELECT Id, Name, Scale FROM Car WHERE IsDefault = 1",
        r => new Car(r.GetInt64(0), r.GetString(1), r.GetInt32(2)))[0];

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
    /// <param name="isSimulated">Returns the records of the simulated track, which are kept separately.</param>
    public IReadOnlyList<LapRecord> GetLapRecords(long trackId, bool isSimulated) => Query(
        """
        SELECT l.Id, p.Id, p.Name, c.Name, l.Milliseconds, l.Mode, l.Date
        FROM Lap l JOIN Player p ON p.Id = l.PlayerId JOIN Car c ON c.Id = l.CarId
        WHERE l.Id IN (
            -- With MIN, SQLite takes the other columns from the row that has the minimum.
            SELECT Id FROM (
                SELECT Id, MIN(Milliseconds) FROM Lap
                WHERE TrackId = $track AND IsSimulated = $simulated
                GROUP BY PlayerId, CarId))
        ORDER BY l.Milliseconds, l.Id
        """,
        r => new LapRecord(
            r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3),
            TimeSpan.FromMilliseconds(r.GetInt64(4)),
            Enum.Parse<SessionMode>(r.GetString(5)),
            DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture)),
        ("$track", trackId), ("$simulated", isSimulated));

    /// <summary>Stores a lap and returns whether it is a record.</summary>
    public LapRecordResult SaveLap(
        long trackId, long playerId, long carId, TimeSpan time, SessionMode mode, DateTimeOffset date, bool isSimulated)
    {
        var records = GetLapRecords(trackId, isSimulated);
        Execute(
            """
            INSERT INTO Lap (TrackId, PlayerId, CarId, IsSimulated, Milliseconds, Mode, Date)
            VALUES ($track, $player, $car, $simulated, $time, $mode, $date)
            """,
            ("$track", trackId), ("$player", playerId), ("$car", carId), ("$simulated", isSimulated),
            ("$time", (long)time.TotalMilliseconds), ("$mode", mode.ToString()),
            ("$date", date.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));

        if (records.All(r => time < r.Time))
            return LapRecordResult.TrackRecord;
        return records.Where(r => r.PlayerId == playerId).All(r => time < r.Time)
            ? LapRecordResult.PersonalBest
            : LapRecordResult.None;
    }

    /// <summary>Deletes a lap. If it held a record, the next best lap of the player with the same car takes its place.</summary>
    public void DeleteLap(long id) => Execute("DELETE FROM Lap WHERE Id = $id", ("$id", id));

    /// <summary>Deletes all laps on a track, and with them its records.</summary>
    public void DeleteLaps(long trackId, bool isSimulated) => Execute(
        "DELETE FROM Lap WHERE TrackId = $track AND IsSimulated = $simulated",
        ("$track", trackId), ("$simulated", isSimulated));

    public string? GetSetting(string key) =>
        Query("SELECT Value FROM Setting WHERE Key = $key", r => r.GetString(0), ("$key", key)).FirstOrDefault();

    public void SaveSetting(string key, string value) => Execute(
        "INSERT INTO Setting (Key, Value) VALUES ($key, $value) ON CONFLICT (Key) DO UPDATE SET Value = excluded.Value",
        ("$key", key), ("$value", value));

    private void UpdateSchema()
    {
        var version = Query("PRAGMA user_version", r => r.GetInt32(0))[0];
        if (version > SchemaUpdates.Length)
            throw new InvalidOperationException("The database was created by a newer version of Carrera Timer.");

        for (; version < SchemaUpdates.Length; version++)
        {
            using var transaction = _connection.BeginTransaction();
            Execute($"{SchemaUpdates[version]} PRAGMA user_version = {version + 1};");
            transaction.Commit();
        }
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
