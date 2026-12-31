using System.Text;

namespace CarreraTimer.ControlUnit;

/// <summary>
/// Encodes and decodes Control Unit frames. Values are sent as ASCII characters
/// '0' + nibble. The last character is a checksum over everything after the command letter.
/// Based on the protocol documented by carreralib (https://github.com/tkem/carreralib, MIT).
/// </summary>
public static class FrameCodec
{
    public const byte PollCommand = (byte)'?';
    public const byte VersionCommand = (byte)'0';

    private const int TimerLength = 12;
    private const int StatusLength = 16;
    private const int ExtendedStatusLength = 18;
    private const int VersionLength = 6;

    /// <summary>
    /// Bluetooth notifications ending with '$' lack the command letter.
    /// Restores it so that all frames have the same layout.
    /// </summary>
    public static byte[] NormalizeNotification(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty || data[^1] != (byte)'$')
            return data.ToArray();

        var command = data.Length == VersionLength ? VersionCommand : PollCommand;
        return [command, .. data[..^1]];
    }

    public static string DecodeVersion(byte[] frame)
    {
        RequireLength(frame, VersionLength);
        RequireChecksum(frame, VersionLength - 1);
        return Encoding.ASCII.GetString(frame, 1, 4);
    }

    public static ControlUnitMessage DecodePollResponse(byte[] frame)
    {
        if (frame.Length < 2 || frame[0] != PollCommand)
            throw new InvalidFrameException("Not a poll response.", frame);

        return frame[1] == (byte)':' ? DecodeStatus(frame) : DecodeTimer(frame);
    }

    private static TimerMessage DecodeTimer(byte[] frame)
    {
        RequireLength(frame, TimerLength);
        RequireChecksum(frame, TimerLength - 1);

        var address = Nibble(frame, 1) - 1;
        if (address is < 0 or > 7)
            throw new InvalidFrameException($"Controller address {address} is out of range.", frame);

        // Bytes are sent most significant first, but the low nibble of each byte comes first.
        uint timestamp = 0;
        for (var i = 2; i < 10; i += 2)
            timestamp = (timestamp << 8) | (uint)ByteAt(frame, i);

        return new TimerMessage(address, timestamp, Nibble(frame, 10));
    }

    private static StatusMessage DecodeStatus(byte[] frame)
    {
        RequireLength(frame, StatusLength);

        // Newer firmware inserts two undocumented characters before the checksum.
        var extended = frame.Length >= ExtendedStatusLength && HasChecksum(frame, ExtendedStatusLength - 1);
        if (!extended)
            RequireChecksum(frame, StatusLength - 1);

        var fuel = new int[8];
        for (var i = 0; i < fuel.Length; i++)
            fuel[i] = Nibble(frame, 2 + i);

        return new StatusMessage(
            fuel,
            StartLight: Nibble(frame, 10),
            Modes: (ControlUnitModes)Nibble(frame, 11),
            PitMask: ByteAt(frame, 12),
            DisplayedDrivers: Nibble(frame, 14),
            Extra: extended ? [Nibble(frame, 15), Nibble(frame, 16)] : []);
    }

    public static byte[] EncodeButtonPress(ControlUnitButton button) => AppendChecksum([(byte)'T', Character((int)button)]);

    public static byte[] EncodeTimerReset() => AppendChecksum([(byte)'=', Character(1), Character(0)]);

    public static byte[] EncodeSpeed(int address, int value) => EncodeSetting(0, address, value);

    public static byte[] EncodeBrake(int address, int value) => EncodeSetting(1, address, value);

    public static byte[] EncodeFuel(int address, int value) => EncodeSetting(2, address, value);

    private static byte[] EncodeSetting(int word, int address, int value)
    {
        const int Repeat = 2;
        ArgumentOutOfRangeException.ThrowIfNegative(address);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(address, 7);
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 15);

        var frame = new List<byte> { (byte)'J' };
        AppendByte(frame, word | (address << 5));
        frame.Add(Character(value));
        frame.Add(Character(Repeat));
        return AppendChecksum(frame);
    }

    internal static byte[] EncodeVersion(string version) =>
        AppendChecksum([VersionCommand, .. Encoding.ASCII.GetBytes(version)]);

    internal static byte[] EncodeTimer(TimerMessage message)
    {
        var frame = new List<byte> { PollCommand, Character(message.Address + 1) };
        for (var shift = 24; shift >= 0; shift -= 8)
            AppendByte(frame, (int)(message.Timestamp >> shift) & 0xFF);
        frame.Add(Character(message.Sector));
        return AppendChecksum(frame);
    }

    internal static byte[] EncodeStatus(StatusMessage message)
    {
        var frame = new List<byte> { PollCommand, (byte)':' };
        frame.AddRange(message.Fuel.Select(Character));
        frame.Add(Character(message.StartLight));
        frame.Add(Character((int)message.Modes));
        AppendByte(frame, message.PitMask);
        frame.Add(Character(message.DisplayedDrivers));
        frame.AddRange(message.Extra.Select(Character));
        return AppendChecksum(frame);
    }

    private static int Nibble(byte[] frame, int index) => frame[index] & 0x0F;

    private static int ByteAt(byte[] frame, int index) => Nibble(frame, index) | (Nibble(frame, index + 1) << 4);

    private static byte Character(int nibble) => (byte)('0' + nibble);

    private static void AppendByte(List<byte> frame, int value)
    {
        frame.Add(Character(value & 0x0F));
        frame.Add(Character(value >> 4));
    }

    private static byte[] AppendChecksum(List<byte> frame) =>
        [.. frame, Character(frame.Skip(1).Sum(b => b) & 0x0F)];

    private static bool HasChecksum(byte[] frame, int index)
    {
        var sum = 0;
        for (var i = 1; i < index; i++)
            sum += frame[i];
        return (sum & 0x0F) == Nibble(frame, index);
    }

    private static void RequireChecksum(byte[] frame, int index)
    {
        if (!HasChecksum(frame, index))
            throw new InvalidFrameException("Wrong checksum.", frame);
    }

    private static void RequireLength(byte[] frame, int minimum)
    {
        if (frame.Length < minimum)
            throw new InvalidFrameException($"Expected at least {minimum} bytes, got {frame.Length}.", frame);
    }
}
