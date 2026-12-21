using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd;
using Xunit;

namespace MicroPlumberd.Tests.Unit;

/// <summary>
/// The shared subscription loop must survive a transient cancellation or disposal from one subscription
/// session when the subscription's own token is still live. It used to return from the loop permanently,
/// so a timed-out gRPC read or a disposed pipe silently stopped the read model for the rest of the process.
/// </summary>
public class SubscriptionRunnerTests
{
    private sealed class TestModel : IEventHandler, ICaughtUpHandler
    {
        public TaskCompletionSource CaughtUpCalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Handle(Metadata m, object ev) => Task.CompletedTask;

        public Task CaughtUp()
        {
            CaughtUpCalled.TrySetResult();
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingSession(Exception toThrow) : ISubscriptionSession
    {
        public IAsyncEnumerable<StreamMessage> Messages => new ThrowingEnumerable(toThrow);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ThrowingEnumerable(Exception toThrow) : IAsyncEnumerable<StreamMessage>, IAsyncEnumerator<StreamMessage>
    {
        public StreamMessage Current => throw new InvalidOperationException("no message was delivered");

        public IAsyncEnumerator<StreamMessage> GetAsyncEnumerator(CancellationToken cancellationToken = default) => this;

        public ValueTask<bool> MoveNextAsync() => ValueTask.FromException<bool>(toThrow);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CaughtUpSession(CancellationToken token) : ISubscriptionSession
    {
        public IAsyncEnumerable<StreamMessage> Messages => YieldAsync();

        private async IAsyncEnumerable<StreamMessage> YieldAsync()
        {
            yield return new StreamMessage.CaughtUp();
            await Task.Delay(Timeout.Infinite, token);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class BlockingSession(CancellationToken token) : ISubscriptionSession
    {
        public IAsyncEnumerable<StreamMessage> Messages => BlockAsync();

        private async IAsyncEnumerable<StreamMessage> BlockAsync()
        {
            await Task.Delay(Timeout.Infinite, token);
            yield break;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeSubscriptionState : ISubscriptionState
    {
        private readonly Queue<Func<ISubscriptionSession>> _sessions;

        public FakeSubscriptionState(CancellationToken token, params Func<ISubscriptionSession>[] sessions)
        {
            CancellationToken = token;
            _sessions = new Queue<Func<ISubscriptionSession>>(sessions);
        }

        public int SubscribeCalls { get; private set; }

        public string StreamName => "test-stream";

        public CancellationToken CancellationToken { get; }

        public ISubscriptionSession Subscribe()
        {
            SubscribeCalls++;
            return _sessions.Count > 0 ? _sessions.Dequeue()() : new BlockingSession(CancellationToken);
        }

        public void Advance(ResolvedEvent e)
        {
        }

        public void Dispose()
        {
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_transient_stream_failure_with_a_live_token_retries_and_resumes_the_subscription(bool useOce)
    {
        using CancellationTokenSource cts = new();
        Exception failure = useOce
            ? new OperationCanceledException("a gRPC call timed out")
            : new ObjectDisposedException("pipe", "the connection was reset");
        FakeSubscriptionState state = new(
            cts.Token,
            () => new ThrowingSession(failure),
            () => new CaughtUpSession(cts.Token));
        PlumberEngine engine = PlumberEngine.Create(
            KurrentDBClientSettings.Create("esdb://admin:changeit@127.0.0.1:2113?tls=false&tlsVerifyCert=false"));
        SubscriptionRunner runner = new(engine, state);
        TestModel model = new();

        await runner.WithHandler(model, (string _, out Type t) =>
        {
            t = typeof(object);
            return true;
        });

        Task resumed = await Task.WhenAny(model.CaughtUpCalled.Task, Task.Delay(TimeSpan.FromSeconds(10), cts.Token));
        await cts.CancelAsync();

        resumed.Should().BeSameAs(model.CaughtUpCalled.Task,
            "an OperationCanceledException or ObjectDisposedException that did not cancel the subscription's own token must retry and resume, not stop the loop");
        state.SubscribeCalls.Should().BeGreaterThanOrEqualTo(2);
    }
}
