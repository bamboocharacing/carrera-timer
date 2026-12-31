namespace CarreraTimer.Racing;

public enum SessionMode
{
    Training,
    Qualification,
    Race,
}

public enum SessionState
{
    /// <summary>Not started yet.</summary>
    Ready,

    /// <summary>Waiting for the green light.</summary>
    Starting,
    Running,
    Paused,

    /// <summary>The time is up or the leader has finished. The others complete their current lap.</summary>
    Finishing,
    Finished,
}

public sealed record SessionOptions
{
    public required SessionMode Mode { get; init; }

    /// <summary>Controller addresses of the players in starting order.</summary>
    public required IReadOnlyList<int> Grid { get; init; }

    /// <summary>Only used in training and qualification.</summary>
    public TimeSpan? TimeLimit { get; init; }

    /// <summary>Only used in a race.</summary>
    public int LapCount { get; init; }
}

/// <param name="Time">Null if the Control Unit clock was reset during the lap.</param>
/// <param name="IsEstimated">
/// The lap began at the green light, which the Control Unit does not timestamp. Not suitable as a record.
/// </param>
public sealed record CompletedLap(int Address, int Number, TimeSpan? Time, bool IsEstimated);
