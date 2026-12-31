using CarreraTimer.Racing;

namespace CarreraTimer.Storage.Tests;

public sealed class DatabaseTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"CarreraTimer-{Guid.NewGuid():N}.db");
    private readonly DateTimeOffset _date = new(2027, 1, 2, 3, 4, 5, TimeSpan.FromHours(1));
    private Database _database;

    public DatabaseTests() => _database = new Database(_path);

    public void Dispose()
    {
        _database.Dispose();
        File.Delete(_path);
    }

    [Fact]
    public void KeepsDataAfterReopening()
    {
        var track = _database.SaveTrack(new Track(0, "Home", 7.5, 2.5));
        var car = _database.SaveCar(new Car(0, "Porsche", 24));
        var player = _database.SavePlayer(new Player(0, "Anna", "ANN", ControllerColor.Green, car.Id));
        _database.SaveCarSettings(player.Id, car.Id, new CarSettings(1, 2, 3));
        _database.SaveSetting("Language", "en");
        _database.SaveSetting("Language", "de");
        Reopen();

        Assert.Equal([track], _database.GetTracks());
        Assert.Equal(2, track.SectionCount);
        Assert.Equal([car], _database.GetCars());
        Assert.Equal([player], _database.GetPlayers());
        Assert.Equal(new CarSettings(1, 2, 3), _database.GetCarSettings(player.Id, car.Id));
        Assert.Equal("de", _database.GetSetting("Language"));
        Assert.Null(_database.GetSetting("Other"));
    }

    [Fact]
    public void UpdatesExistingItems()
    {
        var track = _database.SaveTrack(new Track(0, "Home", 7.5, 2.5));
        var changed = _database.SaveTrack(track with { Name = "It's \"new\"", CheckLane1 = null });

        Assert.Equal([changed], _database.GetTracks());
        Assert.Equal(track.Id, changed.Id);
    }

    [Fact]
    public void UnknownCarSettingsUseDefault() =>
        Assert.Equal(CarSettings.Default, _database.GetCarSettings(1, 1));

    [Fact]
    public void ControllerColorsMustBeUnique()
    {
        var colors = _database.GetControllerColors().Reverse().ToList();
        _database.SaveControllerColors(colors);
        Reopen();
        Assert.Equal(colors, _database.GetControllerColors());

        colors[0] = colors[1];
        Assert.Throws<ArgumentException>(() => _database.SaveControllerColors(colors));
    }

    [Fact]
    public void StoresOnlyImprovedLaps()
    {
        var (track, anna, ben, car) = CreateItems();
        var other = _database.SaveCar(new Car(0, "Other"));

        Assert.Equal(LapRecordResult.TrackRecord, SaveLap(anna, car, 5));
        Assert.Equal(LapRecordResult.None, SaveLap(anna, car, 5));
        Assert.Equal(LapRecordResult.None, SaveLap(anna, car, 6));
        Assert.Equal(LapRecordResult.PersonalBest, SaveLap(ben, car, 5.5));
        Assert.Equal(LapRecordResult.None, SaveLap(ben, other, 5.8));
        Assert.Equal(LapRecordResult.TrackRecord, SaveLap(ben, car, 4.5));

        Assert.Equal(
            [("Ben", "Car", 4.5), ("Anna", "Car", 5), ("Ben", "Other", 5.8)],
            _database.GetLapRecords(track.Id).Select(r => (r.PlayerName, r.CarName, r.Time.TotalSeconds)));
        var record = _database.GetLapRecords(track.Id)[0];
        Assert.Equal(_date, record.Date);
        Assert.Equal(SessionMode.Race, record.Mode);

        LapRecordResult SaveLap(Player player, Car lapCar, double seconds) => _database.SaveLap(
            track.Id, player.Id, lapCar.Id, TimeSpan.FromSeconds(seconds), SessionMode.Race, _date);
    }

    [Fact]
    public void DeletingPlayerAndCarKeepsRecordsButDeletingTrackRemovesThem()
    {
        var (track, anna, _, car) = CreateItems();
        _database.SaveLap(track.Id, anna.Id, car.Id, TimeSpan.FromSeconds(5), SessionMode.Training, _date);

        _database.DeletePlayer(anna.Id);
        _database.DeleteCar(car.Id);
        Assert.DoesNotContain(_database.GetPlayers(), p => p.Id == anna.Id);
        Assert.Empty(_database.GetCars());
        Assert.Equal("Anna", Assert.Single(_database.GetLapRecords(track.Id)).PlayerName);

        _database.DeleteTrack(track.Id);
        Assert.Empty(_database.GetTracks());
        Assert.Empty(_database.GetLapRecords(track.Id));
    }

    private (Track Track, Player Anna, Player Ben, Car Car) CreateItems() => (
        _database.SaveTrack(new Track(0, "Home", 7.5)),
        _database.SavePlayer(new Player(0, "Anna", "ANN")),
        _database.SavePlayer(new Player(0, "Ben", "BEN")),
        _database.SaveCar(new Car(0, "Car")));

    private void Reopen()
    {
        _database.Dispose();
        _database = new Database(_path);
    }
}
