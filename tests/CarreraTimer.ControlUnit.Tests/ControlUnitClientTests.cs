using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Threading.Channels;

namespace CarreraTimer.ControlUnit.Tests;

public class ControlUnitClientTests
{
    private const string FirstTimer = "2003037?>1=$";
    private const string SecondTimer = "20030:9211<$";
    private const string Version = "5321;$";

    private readonly FakeTransport _transport = new();

    [Fact]
    public async Task PollReturnsMessage()
    {
        _transport.AnswerNextRequest(FirstTimer);

        var received = await CreateClient().PollAsync(default);

        Assert.Equal(new TimerMessage(1, 226287, 1), received.Message);
        Assert.Equal(["?"], _transport.Sent);
    }

    [Fact]
    public async Task LateAnswerIsReturnedByNextPollWithoutSendingAgain()
    {
        var client = CreateClient();
        await Assert.ThrowsAsync<TimeoutException>(() => client.PollAsync(default));
        _transport.Notify(FirstTimer);

        var received = await client.PollAsync(default);

        Assert.Equal(new TimerMessage(1, 226287, 1), received.Message);
        Assert.Equal(["?"], _transport.Sent);
    }

    [Fact]
    public async Task TimerArrivingDuringOtherRequestIsKept()
    {
        var client = CreateClient();
        _transport.AnswerNextRequest(FirstTimer, SecondTimer, Version);

        Assert.Equal("5321", await client.GetVersionAsync(default));
        Assert.Equal(new TimerMessage(1, 226287, 1), (await client.PollAsync(default)).Message);
        Assert.Equal(new TimerMessage(1, 236050, 1), (await client.PollAsync(default)).Message);
    }

    [Fact]
    public async Task RepeatedTimerIsMarked()
    {
        var client = CreateClient();
        foreach (var timer in new[] { FirstTimer, FirstTimer, SecondTimer })
            _transport.Notify(timer);

        Assert.False((await client.PollAsync(default)).IsRepeat);
        Assert.True((await client.PollAsync(default)).IsRepeat);
        Assert.False((await client.PollAsync(default)).IsRepeat);
    }

    [Fact]
    public async Task UnexpectedFrameIsReported()
    {
        var client = CreateClient();
        var unexpected = new List<string>();
        client.UnexpectedFrame += frame => unexpected.Add(Encoding.ASCII.GetString(frame));
        _transport.AnswerNextRequest("J60910", FirstTimer);

        await client.PollAsync(default);

        Assert.Equal(["J60910"], unexpected);
    }

    [Fact]
    public async Task CancellationIsNotReportedAsTimeout()
    {
        using var cancellation = new CancellationTokenSource();
        var poll = CreateClient(TimeSpan.FromMinutes(1)).PollAsync(cancellation.Token);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => poll);
    }

    private ControlUnitClient CreateClient(TimeSpan? timeout = null) =>
        new(_transport) { ResponseTimeout = timeout ?? TimeSpan.FromMilliseconds(100) };

    private sealed class FakeTransport : IControlUnitTransport
    {
        private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
        private string[] _answers = [];

        public List<string> Sent { get; } = [];

        public void AnswerNextRequest(params string[] notifications) => _answers = notifications;

        public void Notify(string notification) => _incoming.Writer.TryWrite(Encoding.ASCII.GetBytes(notification));

        public Task SendAsync(byte[] frame, CancellationToken cancellationToken)
        {
            Sent.Add(Encoding.ASCII.GetString(frame));
            foreach (var answer in _answers)
                Notify(answer);
            _answers = [];
            return Task.CompletedTask;
        }

        public ValueTask<byte[]> ReceiveAsync(CancellationToken cancellationToken) =>
            _incoming.Reader.ReadAsync(cancellationToken);

        public bool TryReceive([NotNullWhen(true)] out byte[]? frame) => _incoming.Reader.TryRead(out frame);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
