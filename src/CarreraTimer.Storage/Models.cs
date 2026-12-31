using CarreraTimer.Racing;

namespace CarreraTimer.Storage;

// New items have the id 0.

/// <param name="CheckLane1">Distance of the first Check Lane from the finish line in meters.</param>
/// <param name="CheckLane2">Distance of the second Check Lane from the finish line in meters.</param>
public sealed record Track(long Id, string Name, double Length, double? CheckLane1 = null, double? CheckLane2 = null)
{
    public int SectionCount => 1 + (CheckLane1 is null ? 0 : 1) + (CheckLane2 is null ? 0 : 1);
}

public sealed record Player(
    long Id, string Name, string ShortName, ControllerColor? LastColor = null, long? LastCarId = null);

/// <param name="Name">Empty for the default car.</param>
/// <param name="Scale">32 for 1:32, 24 for 1:24. Used for the scale speed.</param>
public sealed record Car(long Id, string Name, int Scale = 32);

public sealed record CarSettings(int Speed, int Brake, int Fuel)
{
    public static CarSettings Default { get; } = new(Speed: 10, Brake: 10, Fuel: 15);
}

public enum ControllerColor
{
    Red,
    Blue,
    Yellow,
    Green,
    Orange,
    White,
    Black,
    Purple,
    Pink,
    Gray,
}

/// <param name="LapId">The lap that holds the record.</param>
/// <param name="CarName">Empty for the default car.</param>
public sealed record LapRecord(
    long LapId, long PlayerId, string PlayerName, string CarName, TimeSpan Time, SessionMode Mode, DateTimeOffset Date);

public enum LapRecordResult
{
    None,
    PersonalBest,
    TrackRecord,
}
