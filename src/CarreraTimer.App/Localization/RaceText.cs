namespace CarreraTimer.App.Localization;

/// <summary>Formats times and speeds for display.</summary>
public static class RaceText
{
    public const string None = "–";

    private static string Separator => Localizer.Instance.Culture.NumberFormat.NumberDecimalSeparator;

    public static string LapTime(TimeSpan? time)
    {
        if (time is not { } t)
            return None;
        var seconds = $"{t.Seconds:00}{Separator}{t.Milliseconds:000}";
        return t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes}:{seconds}" : seconds.TrimStart('0') is var s && s.StartsWith(Separator) ? "0" + s : s;
    }

    public static string Difference(TimeSpan? difference)
    {
        if (difference is not { } d)
            return "";
        var sign = d < TimeSpan.Zero ? "−" : "+";
        return sign + LapTime(d.Duration());
    }

    public static string Clock(TimeSpan time) => time.TotalHours >= 1
        ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
        : $"{time.Minutes:00}:{time.Seconds:00}";

    public static string Speed(double kilometersPerHour) =>
        kilometersPerHour.ToString(kilometersPerHour < 100 ? "0.0" : "0", Localizer.Instance.Culture);
}
