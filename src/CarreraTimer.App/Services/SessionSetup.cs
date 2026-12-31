using CarreraTimer.Racing;
using CarreraTimer.Storage;

namespace CarreraTimer.App.Services;

/// <summary>Everything needed to run a session.</summary>
/// <param name="Entries">Participants in starting order.</param>
public sealed record SessionSetup(
    Track Track, SessionMode Mode, TimeSpan? TimeLimit, int LapCount, IReadOnlyList<SessionEntry> Entries);

public sealed record SessionEntry(
    Player Player, Car Car, ControllerColor Color, int Address, CarSettings Settings);
