namespace CarreraTimer.ControlUnit;

public enum ConnectionState
{
    Searching,
    Connected,
}

/// <param name="ReceivedAt">Timestamp of the <see cref="TimeProvider"/> when the message arrived.</param>
public readonly record struct TrackEvent(ReceivedMessage Received, long ReceivedAt);

/// <summary>
/// Keeps a connection to the track open, polls it in the background and reconnects when it is lost.
/// Events are raised on a background thread, and handlers must return quickly.
/// </summary>
/// <param name="connect">Opens a connection, or returns null if no track was found.</param>
public sealed class TrackConnection(
    Func<CancellationToken, Task<IControlUnitTransport?>> connect, TimeProvider timeProvider) : IAsyncDisposable
{
    private const int MaximumFailures = 5;
    private static readonly TimeSpan PollPause = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(2);

    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Queue<Command> _commands = new();
    private CancellationTokenSource? _current;
    private Task? _loop;

    public event Action<ConnectionState>? StateChanged;
    public event Action<TrackEvent>? Received;

    public ConnectionState State { get; private set; } = ConnectionState.Searching;

    /// <summary>Why the last connection attempt failed or the connection was lost.</summary>
    public string? LastError { get; private set; }

    public void Start() => _loop ??= Task.Run(RunAsync);

    /// <summary>Drops the current connection and connects again.</summary>
    public void Reconnect()
    {
        lock (_lock)
            _current?.Cancel();
    }

    /// <summary>Runs a command between two polls.</summary>
    /// <exception cref="IOException">The track is not connected.</exception>
    /// <exception cref="TimeoutException">The Control Unit did not answer.</exception>
    public Task ExecuteAsync(Func<ControlUnitClient, CancellationToken, Task> action)
    {
        var command = new Command(action);
        lock (_lock)
        {
            if (State != ConnectionState.Connected)
                return Task.FromException(NotConnected());
            _commands.Enqueue(command);
        }

        return command.Completion.Task;
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_loop is not null)
            await _loop;
        _stop.Dispose();
    }

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            using var current = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            lock (_lock)
                _current = current;

            var retryImmediately = false;
            try
            {
                await using var transport = await connect(current.Token);
                if (transport is not null)
                    await PollAsync(new ControlUnitClient(transport), current.Token);
            }
            catch (OperationCanceledException) when (current.IsCancellationRequested)
            {
                retryImmediately = true;
            }
            catch (Exception ex)
            {
                // Bluetooth can fail in many ways. Every failure is handled by trying again.
                LastError = ex.Message;
            }
            finally
            {
                lock (_lock)
                    _current = null;
                SetState(ConnectionState.Searching);
            }

            if (!retryImmediately)
                await Task.Delay(RetryPause, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task PollAsync(ControlUnitClient client, CancellationToken cancellationToken)
    {
        var failures = 0;
        while (true)
        {
            try
            {
                var received = await client.PollAsync(cancellationToken);
                var receivedAt = timeProvider.GetTimestamp();
                failures = 0;
                LastError = null;
                SetState(ConnectionState.Connected);
                Received?.Invoke(new TrackEvent(received, receivedAt));

                await RunCommandsAsync(client, cancellationToken);
                if (received.Message is StatusMessage)
                    await Task.Delay(PollPause, cancellationToken);
            }
            catch (Exception ex) when (ex is TimeoutException or InvalidFrameException)
            {
                if (++failures >= MaximumFailures)
                    throw new IOException("The Control Unit stopped answering.", ex);
            }
        }
    }

    private async Task RunCommandsAsync(ControlUnitClient client, CancellationToken cancellationToken)
    {
        while (true)
        {
            Command? command;
            lock (_lock)
            {
                if (!_commands.TryDequeue(out command))
                    return;
            }

            try
            {
                await command.Action(client, cancellationToken);
                command.Completion.SetResult();
            }
            catch (TimeoutException ex)
            {
                command.Completion.SetException(ex);
            }
            catch (Exception)
            {
                command.Completion.SetException(NotConnected());
                throw;
            }
        }
    }

    private void SetState(ConnectionState state)
    {
        lock (_lock)
        {
            if (state == State)
                return;
            State = state;
            if (state != ConnectionState.Connected)
            {
                while (_commands.TryDequeue(out var command))
                    command.Completion.SetException(NotConnected());
            }
        }

        StateChanged?.Invoke(state);
    }

    private static IOException NotConnected() => new("The track is not connected.");

    private sealed record Command(Func<ControlUnitClient, CancellationToken, Task> Action)
    {
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
