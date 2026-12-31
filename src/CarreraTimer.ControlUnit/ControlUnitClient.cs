namespace CarreraTimer.ControlUnit;

/// <summary>
/// Sends requests to the Control Unit and decodes the answers.
/// Calls must not overlap. Timer events are never discarded, because a lost one cannot be requested again.
/// </summary>
public sealed class ControlUnitClient(IControlUnitTransport transport)
{
    private readonly Queue<byte[]> _waitingPollResponses = new();
    private readonly TimerMessage?[] _lastTimers = new TimerMessage?[8];

    public TimeSpan ResponseTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Raised for frames that do not answer a request.</summary>
    public event Action<byte[]>? UnexpectedFrame;

    public async Task<string> GetVersionAsync(CancellationToken cancellationToken) =>
        FrameCodec.DecodeVersion(await RequestAsync([FrameCodec.VersionCommand], cancellationToken));

    public Task PressAsync(ControlUnitButton button, CancellationToken cancellationToken) =>
        RequestAsync(FrameCodec.EncodeButtonPress(button), cancellationToken);

    public Task ResetTimerAsync(CancellationToken cancellationToken) =>
        RequestAsync(FrameCodec.EncodeTimerReset(), cancellationToken);

    public Task SetSpeedAsync(int address, int value, CancellationToken cancellationToken) =>
        RequestAsync(FrameCodec.EncodeSpeed(address, value), cancellationToken);

    public Task SetBrakeAsync(int address, int value, CancellationToken cancellationToken) =>
        RequestAsync(FrameCodec.EncodeBrake(address, value), cancellationToken);

    public Task SetFuelAsync(int address, int value, CancellationToken cancellationToken) =>
        RequestAsync(FrameCodec.EncodeFuel(address, value), cancellationToken);

    /// <summary>Returns the next timer event, or the current status if no event is waiting.</summary>
    /// <exception cref="TimeoutException">The Control Unit did not answer in time.</exception>
    /// <exception cref="InvalidFrameException">The answer could not be decoded.</exception>
    public async Task<ReceivedMessage> PollAsync(CancellationToken cancellationToken)
    {
        // Late answers to earlier polls come first, so requests and answers get back in step.
        while (transport.TryReceive(out var data))
            Sort(FrameCodec.NormalizeNotification(data));

        if (!_waitingPollResponses.TryDequeue(out var frame))
            frame = await RequestAsync([FrameCodec.PollCommand], cancellationToken);

        var message = FrameCodec.DecodePollResponse(frame);
        return new ReceivedMessage(message, frame, IsRepeat(message));
    }

    private bool IsRepeat(ControlUnitMessage message)
    {
        if (message is not TimerMessage timer)
            return false;

        var isRepeat = timer == _lastTimers[timer.Address];
        _lastTimers[timer.Address] = timer;
        return isRepeat;
    }

    private async Task<byte[]> RequestAsync(byte[] request, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ResponseTimeout);
        try
        {
            await transport.SendAsync(request, timeout.Token);
            while (true)
            {
                var frame = FrameCodec.NormalizeNotification(await transport.ReceiveAsync(timeout.Token));
                if (frame.Length > 0 && frame[0] == request[0])
                    return frame;
                Sort(frame);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The Control Unit did not answer in time.");
        }
    }

    private void Sort(byte[] frame)
    {
        if (frame.Length > 0 && frame[0] == FrameCodec.PollCommand)
            _waitingPollResponses.Enqueue(frame);
        else
            UnexpectedFrame?.Invoke(frame);
    }
}
