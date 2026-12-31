using System.Text;

namespace CarreraTimer.ControlUnit.Tests;

public class FrameCodecTests
{
    // The first three frames come from the carreralib test suite.
    [Theory]
    [InlineData("?2003037?>1=", 1, 226287u, 1)]
    [InlineData("?20030:9211<", 1, 236050u, 1)]
    [InlineData("?200301<?618", 1, 246127u, 1)]
    [InlineData("?12143658727", 0, 0x12345678u, 2)]
    public void DecodesTimer(string frame, int address, uint timestamp, int sector)
    {
        Assert.Equal(new TimerMessage(address, timestamp, sector), FrameCodec.DecodePollResponse(Bytes(frame)));
    }

    [Theory]
    [InlineData("?:>>>>>>0006008<", new int[0])]
    [InlineData("?:>>>>>>000600812?", new[] { 1, 2 })]
    public void DecodesStatus(string frame, int[] extra)
    {
        var status = Assert.IsType<StatusMessage>(FrameCodec.DecodePollResponse(Bytes(frame)));

        Assert.Equal([14, 14, 14, 14, 14, 14, 0, 0], status.Fuel);
        Assert.Equal(0, status.StartLight);
        Assert.Equal(ControlUnitModes.RealFuel | ControlUnitModes.PitLane, status.Modes);
        Assert.Equal(0, status.PitMask);
        Assert.Equal(8, status.DisplayedDrivers);
        Assert.Equal(extra, status.Extra);
    }

    [Fact]
    public void DecodesPitMaskWithLowNibbleFirst()
    {
        // Pit characters "12": controller 1 (0x01) and controller 6 (0x20).
        var status = Assert.IsType<StatusMessage>(FrameCodec.DecodePollResponse(Bytes("?:00000000041289")));

        Assert.Equal([0, 5], Enumerable.Range(0, 8).Where(status.IsInPit));
    }

    [Fact]
    public void DecodesVersion() => Assert.Equal("5321", FrameCodec.DecodeVersion(Bytes("05321;")));

    [Theory]
    [InlineData("5321;$", "05321;")]
    [InlineData("2003037?>1=$", "?2003037?>1=")]
    [InlineData(":>>>>>>0006008<$", "?:>>>>>>0006008<")]
    [InlineData("?2003037?>1=", "?2003037?>1=")]
    [InlineData("", "")]
    public void RestoresCommandLetter(string notification, string expected) =>
        Assert.Equal(expected, Encoding.ASCII.GetString(FrameCodec.NormalizeNotification(Bytes(notification))));

    [Theory]
    [InlineData("?2003037?>1<")]
    [InlineData("?:>>>>>>0006008=")]
    [InlineData("?2003")]
    [InlineData("?:>>>")]
    [InlineData("?")]
    [InlineData("?0000000000")]
    [InlineData("J60910")]
    public void RejectsInvalidPollResponse(string frame) =>
        Assert.Throws<InvalidFrameException>(() => FrameCodec.DecodePollResponse(Bytes(frame)));

    [Fact]
    public void EncodesFramesUsedBySimulator()
    {
        Assert.Equal(Bytes("?2003037?>1="), FrameCodec.EncodeTimer(new TimerMessage(1, 226287, 1)));
        Assert.Equal(Bytes("?:>>>>>>0006008<"), FrameCodec.EncodeStatus(new StatusMessage(
            [14, 14, 14, 14, 14, 14, 0, 0], 0, ControlUnitModes.RealFuel | ControlUnitModes.PitLane, 0, 8, [])));
        Assert.Equal(Bytes("05321;"), FrameCodec.EncodeVersion("5321"));
    }

    [Fact]
    public void EncodesCommands()
    {
        Assert.Equal(Bytes("T22"), FrameCodec.EncodeButtonPress(ControlUnitButton.StartEnter));
        Assert.Equal(Bytes("=101"), FrameCodec.EncodeTimerReset());
        Assert.Equal(Bytes("J00?21"), FrameCodec.EncodeSpeed(0, 15));
        Assert.Equal(Bytes("J1082;"), FrameCodec.EncodeBrake(0, 8));
        Assert.Equal(Bytes("J22?25"), FrameCodec.EncodeFuel(1, 15));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(8, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 16)]
    public void RejectsSettingsOutOfRange(int address, int value) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => FrameCodec.EncodeSpeed(address, value));

    private static byte[] Bytes(string text) => Encoding.ASCII.GetBytes(text);
}
