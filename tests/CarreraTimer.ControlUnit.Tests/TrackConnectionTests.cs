using System.Collections.Concurrent;

namespace CarreraTimer.ControlUnit.Tests;

public class TrackConnectionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task DeliversMessagesAndRunsCommands()
    {
        await using var connection = Connect(_ => new SimulatedTransport(TimeProvider.System));
        var lights = new BlockingCollection<int>();
        connection.Received += e =>
        {
            if (e.Received.Message is StatusMessage status)
                lights.Add(status.StartLight);
        };
        await StartAndWaitAsync(connection);

        await connection.ExecuteAsync((client, token) => client.PressAsync(ControlUnitButton.StartEnter, token)).WaitAsync(Timeout);

        Assert.Contains(StartLights.Waiting, lights.GetConsumingEnumerable(new CancellationTokenSource(Timeout).Token));
    }

    [Fact]
    public async Task CommandFailsWithoutConnection()
    {
        await using var connection = Connect(_ => null);
        connection.Start();

        await Assert.ThrowsAsync<IOException>(() => connection.ExecuteAsync((_, _) => Task.CompletedTask));
    }

    [Fact]
    public async Task ReconnectsAndReportsLostConnection()
    {
        var attempts = 0;
        await using var connection = Connect(_ =>
        {
            attempts++;
            return new SimulatedTransport(TimeProvider.System);
        });
        await StartAndWaitAsync(connection);

        var command = connection.ExecuteAsync((_, _) => throw new IOException("Lost"));
        await Assert.ThrowsAsync<IOException>(() => command.WaitAsync(Timeout));
        await WaitForStateAsync(connection, ConnectionState.Searching);
        await WaitForStateAsync(connection, ConnectionState.Connected);

        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task ReconnectOpensNewConnection()
    {
        var attempts = 0;
        await using var connection = Connect(_ =>
        {
            attempts++;
            return new SimulatedTransport(TimeProvider.System);
        });
        await StartAndWaitAsync(connection);

        var searching = NextStateAsync(connection, ConnectionState.Searching);
        connection.Reconnect();
        await searching;
        await WaitForStateAsync(connection, ConnectionState.Connected);

        Assert.Equal(2, attempts);
    }

    private static TrackConnection Connect(Func<CancellationToken, IControlUnitTransport?> connect) =>
        new(token => Task.FromResult(connect(token)), TimeProvider.System);

    private static Task StartAndWaitAsync(TrackConnection connection)
    {
        connection.Start();
        return WaitForStateAsync(connection, ConnectionState.Connected);
    }

    private static async Task WaitForStateAsync(TrackConnection connection, ConnectionState state)
    {
        var next = NextStateAsync(connection, state);
        if (connection.State != state)
            await next;
    }

    private static Task NextStateAsync(TrackConnection connection, ConnectionState state)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.StateChanged += s =>
        {
            if (s == state)
                reached.TrySetResult();
        };
        return reached.Task.WaitAsync(Timeout);
    }
}
