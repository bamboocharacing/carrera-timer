namespace CarreraTimer.ControlUnit;

/// <summary>Meaning of <see cref="StatusMessage.StartLight"/>, derived from the carreralib demo app.</summary>
public static class StartLights
{
    /// <summary>All lights are on and the cars are stopped. Pressing START begins the countdown.</summary>
    public const int Waiting = 1;

    public static bool IsStopped(int light) => light is not (0 or 7);

    public static bool IsCountdown(int light) => light is >= 2 and <= 6;
}
