namespace CarreraTimer.Racing.Tests;

internal sealed class ManualTimeProvider : TimeProvider
{
    private long _milliseconds = 50_000;

    public override long TimestampFrequency => 1000;

    public override long GetTimestamp() => _milliseconds;

    public void Advance(double seconds) => _milliseconds += (long)Math.Round(seconds * 1000);
}
