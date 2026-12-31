namespace CarreraTimer.ControlUnit;

/// <summary>A decoded answer to a poll request.</summary>
public abstract record ControlUnitMessage;

/// <summary>A car passed a sensor.</summary>
/// <param name="Address">Zero-based controller address: 0-5 players, 6 autonomous car, 7 pace car.</param>
/// <param name="Timestamp">Control Unit clock in milliseconds.</param>
/// <param name="Sector">1 for the finish line, 2 or 3 for Check Lanes.</param>
public sealed record TimerMessage(int Address, uint Timestamp, int Sector) : ControlUnitMessage;

/// <summary>Current state, returned when no timer event is waiting.</summary>
/// <param name="Fuel">Fuel level (0-15) for each of the 8 addresses.</param>
/// <param name="StartLight">Start light indicator (0-9).</param>
/// <param name="PitMask">Pit lane bit for each address.</param>
/// <param name="DisplayedDrivers">Number of drivers to display (6 or 8).</param>
/// <param name="Extra">Two undocumented bytes sent by newer firmware, otherwise empty.</param>
public sealed record StatusMessage(
    IReadOnlyList<int> Fuel,
    int StartLight,
    ControlUnitModes Modes,
    int PitMask,
    int DisplayedDrivers,
    IReadOnlyList<int> Extra) : ControlUnitMessage
{
    public bool IsInPit(int address) => (PitMask & (1 << address)) != 0;
}

[Flags]
public enum ControlUnitModes
{
    None = 0,
    Fuel = 0x1,
    RealFuel = 0x2,
    PitLane = 0x4,
    LapCounter = 0x8,
}

/// <summary>A decoded message together with the bytes it came from.</summary>
/// <param name="IsRepeat">The same timer event was already reported and must not be counted again.</param>
public readonly record struct ReceivedMessage(ControlUnitMessage Message, byte[] Frame, bool IsRepeat);

/// <summary>A frame has a wrong length or checksum.</summary>
public sealed class InvalidFrameException(string message, byte[] frame) : Exception(message)
{
    public byte[] Frame { get; } = frame;
}
