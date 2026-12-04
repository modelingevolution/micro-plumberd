using System.Text.Json;
using FluentAssertions;
using MicroPlumberd.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MicroPlumberd.Tests.Unit;

/// <summary>
/// Named command queues: the commands of ONE named queue run one after another, in the order they were enqueued;
/// different queues run side by side; a command without a queue is not ordered at all (there is no default queue).
/// </summary>
public class NamedCommandQueueTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Commands_of_one_queue_run_one_after_another_in_the_order_they_were_enqueued()
    {
        var queues = new NamedCommandQueues();
        var log = new List<string>();
        var firstMayEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = queues.Enqueue("q", async () =>
        {
            lock (log) log.Add("1 start");
            firstStarted.SetResult();
            await firstMayEnd.Task;
            lock (log) log.Add("1 end");
        });
        var second = queues.Enqueue("q", () => { lock (log) log.Add("2"); return Task.CompletedTask; });
        var third = queues.Enqueue("q", () => { lock (log) log.Add("3"); return Task.CompletedTask; });

        await firstStarted.Task.WaitAsync(Limit);
        await Task.Delay(100);
        lock (log) log.Should().Equal("1 start");   // the second has NOT started while the first runs

        firstMayEnd.SetResult();
        await Task.WhenAll(first, second, third).WaitAsync(Limit);
        log.Should().Equal("1 start", "1 end", "2", "3");
    }

    [Fact]
    public async Task Different_queues_run_side_by_side()
    {
        var queues = new NamedCommandQueues();
        var aMayEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var a = queues.Enqueue("a", () => aMayEnd.Task);
        var b = queues.Enqueue("b", () => { bRan.SetResult(); return Task.CompletedTask; });

        await bRan.Task.WaitAsync(Limit);           // b ran although a is still running
        a.IsCompleted.Should().BeFalse();
        aMayEnd.SetResult();
        await Task.WhenAll(a, b).WaitAsync(Limit);
    }

    [Fact]
    public async Task A_command_that_throws_does_not_block_the_next_one()
    {
        var queues = new NamedCommandQueues();
        var ran = false;

        var failing = queues.Enqueue("q", () => throw new InvalidOperationException("boom"));
        var next = queues.Enqueue("q", () => { ran = true; return Task.CompletedTask; });

        await Task.WhenAll(failing, next).WaitAsync(Limit);
        failing.IsFaulted.Should().BeFalse();
        ran.Should().BeTrue();
    }

    [Fact]
    public async Task An_idle_queue_is_forgotten()
    {
        var queues = new NamedCommandQueues();
        for (var i = 0; i < 50; i++)
            await queues.Enqueue($"program-edit/{i}", () => Task.CompletedTask).WaitAsync(Limit);

        var deadline = DateTime.UtcNow + Limit;
        while (queues.ActiveQueues != 0 && DateTime.UtcNow < deadline) await Task.Delay(10);
        queues.ActiveQueues.Should().Be(0);
    }

    [Fact]
    public void There_is_no_default_queue()
    {
        Action unnamed = () => _ = new CommandQueue(" ");
        unnamed.Should().Throw<ArgumentException>();

        Action viaDefault = () => default(CommandQueue).NameOrThrow();
        viaDefault.Should().Throw<ArgumentException>();

        CommandQueue fromString = "program-edit/7";
        fromString.Should().Be(new CommandQueue("program-edit/7"));
        Action fromEmpty = () => { CommandQueue q = ""; };
        fromEmpty.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task A_bus_that_does_not_carry_the_queue_refuses_it_instead_of_ignoring_it()
    {
        ICommandBus bus = new FakeCommandBus();   // implements only the two original methods

        Func<Task> send = () => bus.SendAsync(Guid.NewGuid(), new object(), "q");
        Func<Task> queue = () => bus.QueueAsync(Guid.NewGuid(), new object(), "q");

        await send.Should().ThrowAsync<NotSupportedException>();
        await queue.Should().ThrowAsync<NotSupportedException>();

        await bus.SendAsync(Guid.NewGuid(), new object());         // no queue: the original overload, as always
        await bus.SendAsync(Guid.NewGuid(), new object(), timeout: null);   // (a bare literal null as the third argument is ambiguous since a string converts to a queue)
        await bus.SendAsync(Guid.NewGuid(), new object(), TimeSpan.FromSeconds(1));
        ((FakeCommandBus)bus).SentCommands.Should().HaveCount(3);
    }

    [Fact]
    public async Task The_queue_travels_as_an_argument_through_a_bus_that_carries_it()
    {
        ICommandBus bus = new RecordingBus();

        await bus.SendAsync(Guid.NewGuid(), new object(), "program-edit/7");
        await bus.QueueAsync(Guid.NewGuid(), new object(), new CommandQueue("program-edit/8"));
        await bus.SendAsync(Guid.NewGuid(), new object());

        ((RecordingBus)bus).QueuesSeen.Should().Equal("program-edit/7", "program-edit/8", null);
    }

    [Fact]
    public async Task A_command_executed_in_process_cannot_be_sent_to_a_queue()
    {
        var inner = new RecordingBus();
        var registry = new InProcCommandRegistry();
        registry.Register(typeof(TestInProcCommand), isSingleton: true);
        var services = new ServiceCollection();
        services.AddLogging();
        await using var sp = services.BuildServiceProvider();
        ICommandBus bus = new InProcCommandBusDecorator(inner, registry, sp, sp.GetRequiredService<ILogger<InProcCommandBusDecorator>>());

        Func<Task> inProc = () => bus.SendAsync(Guid.NewGuid(), new TestInProcCommand(Guid.NewGuid(), "x"), "q");
        await inProc.Should().ThrowAsync<InvalidOperationException>();

        await bus.SendAsync(Guid.NewGuid(), new TestRemoteCommand(Guid.NewGuid(), "x"), "q");   // through the store: carried on
        inner.QueuesSeen.Should().Equal("q");
    }

    [Theory]
    [InlineData("""{"RecipientId":"r","Queue":"program-edit/7"}""", "program-edit/7")]
    [InlineData("""{"RecipientId":"r"}""", null)]
    [InlineData("""{"RecipientId":"r","Queue":null}""", null)]
    [InlineData("""{"RecipientId":"r","Queue":""}""", null)]
    public void The_queue_name_is_read_from_the_metadata(string json, string? expected)
    {
        var m = new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, "s", JsonDocument.Parse(json).RootElement);
        m.QueueName().Should().Be(expected);
    }

    private sealed class RecordingBus : ICommandBus
    {
        public List<string?> QueuesSeen { get; } = new();

        public Task SendAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = false, CancellationToken token = default)
        {
            QueuesSeen.Add(null);
            return Task.CompletedTask;
        }

        public Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = true, CancellationToken token = default)
            => SendAsync(recipientId, command, timeout, fireAndForget, token);

        public Task SendAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = false, CancellationToken token = default)
        {
            QueuesSeen.Add(queue.NameOrThrow());
            return Task.CompletedTask;
        }

        public Task QueueAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = true, CancellationToken token = default)
            => SendAsync(recipientId, command, queue, timeout, fireAndForget, token);

        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
