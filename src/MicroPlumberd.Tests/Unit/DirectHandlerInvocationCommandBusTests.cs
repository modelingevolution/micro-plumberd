using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Tests.App.Srv;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Tests.Unit;

/// <summary>
/// feature-004 design.md § Tests: a command declared <see cref="DirectHandlerInvocationAttribute"/> is executed by its handler
/// inside the send; every other command, and every send that names a queue, goes to the store-backed bus.
/// The container is built by the product's own registrations: <c>AddPlumberd()</c> decorates the store-backed bus (here a
/// recording one), <c>AddScopedCommandHandler</c> / <c>AddSingletonCommandHandler</c> register the handler.
/// </summary>
public sealed class DirectHandlerInvocationCommandBusTests : IAsyncDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly RecordingCommandBus _storeBus = new();
    private readonly string _key = Guid.NewGuid().ToString("N");
    private ServiceProvider? _services;

    private ICommandBus ScopedHandlerBus() =>
        Build(services => services.AddScopedCommandHandler<DirectHandlerInvocationCommandHandler>());

    private ICommandBus SingletonHandlerBus() =>
        Build(services => services.AddSingletonCommandHandler<DirectHandlerInvocationCommandHandler>());

    private ICommandBus Build(Action<IServiceCollection> addHandler)
    {
        var services = new ServiceCollection().AddLogging().AddSingleton<ICommandBus>(_storeBus).AddPlumberd();
        addHandler(services);
        _services = services.BuildServiceProvider();
        return _services.GetRequiredService<ICommandBus>();
    }

    [Fact]
    public async Task A_direct_command_reaches_its_handler_and_the_store_bus_sees_nothing()
    {
        var bus = ScopedHandlerBus();

        await bus.SendAsync(_key, new DirectWork { Label = "a" });

        HandlerStepLog.ReadWhat(_key).Should().Contain("a");
        _storeBus.Received.Should().BeEmpty();
    }

    [Fact]
    public async Task A_direct_command_queued_without_a_queue_name_reaches_its_handler_and_the_store_bus_sees_nothing()
    {
        var bus = ScopedHandlerBus();

        await bus.QueueAsync(_key, new DirectWork { Label = "a" });

        HandlerStepLog.ReadWhat(_key).Should().Contain("a");
        _storeBus.Received.Should().BeEmpty();
    }

    [Fact]
    public async Task A_command_without_the_attribute_goes_to_the_store_bus_and_no_handler_runs()
    {
        var bus = ScopedHandlerBus();
        var command = new StoreWork { Label = "a" };

        await bus.SendAsync(_key, command);

        _storeBus.Received.Should().Equal(new Received(_key, command, null));
        HandlerStepLog.Read(_key).Should().BeEmpty();
    }

    [Fact]
    public async Task Direct_commands_one_sender_awaits_are_executed_in_the_order_sent()
    {
        var bus = ScopedHandlerBus();

        foreach (var label in new[] { "a", "b", "c", "d" })
            await bus.SendAsync(_key, new DirectWork { Label = label });

        HandlerStepLog.ReadWhat(_key).Where(x => x != "disposed").Should().Equal("a", "b", "c", "d");
    }

    [Fact]
    public async Task A_direct_stop_completes_while_a_direct_command_of_the_same_handler_is_still_running()
    {
        var bus = ScopedHandlerBus();
        var gate = HandlerGate.Arm(_key, "long");

        var work = bus.SendAsync(_key, new DirectWork { Label = "long" });
        await gate.Entered.WaitAsync(Limit);
        await bus.SendAsync(_key, new DirectStop()).WaitAsync(Limit);

        work.IsCompleted.Should().BeFalse();
        HandlerStepLog.ReadWhat(_key).Should().Equal("long", "stop", "disposed");
        gate.Open();
        await work.WaitAsync(Limit);
    }

    [Fact]
    public async Task A_scoped_handler_is_a_new_instance_per_command_disposed_when_the_command_ends()
    {
        var bus = ScopedHandlerBus();

        await bus.SendAsync(_key, new DirectWork { Label = "a" });
        var afterFirst = HandlerStepLog.Read(_key);
        await bus.SendAsync(_key, new DirectWork { Label = "b" });

        afterFirst.Select(x => x.What).Should().Equal("a", "disposed");
        afterFirst[1].Handler.Should().Be(afterFirst[0].Handler);
        var steps = HandlerStepLog.Read(_key);
        steps.Select(x => x.What).Should().Equal("a", "disposed", "b", "disposed");
        steps[2].Handler.Should().NotBe(steps[0].Handler);
        steps[3].Handler.Should().Be(steps[2].Handler);
    }

    [Fact]
    public async Task A_singleton_handler_is_the_same_instance_for_every_command()
    {
        var bus = SingletonHandlerBus();

        await bus.SendAsync(_key, new DirectWork { Label = "a" });
        await bus.SendAsync(_key, new DirectWork { Label = "b" });

        var steps = HandlerStepLog.Read(_key);
        steps.Select(x => x.What).Should().Equal("a", "b");
        steps[1].Handler.Should().Be(steps[0].Handler);
    }

    [Fact]
    public async Task A_fault_thrown_by_the_handler_reaches_the_sender_with_its_data()
    {
        var bus = ScopedHandlerBus();

        var send = () => bus.SendAsync(_key, new FailingDirectWork { Reason = "jammed" });

        var fault = (await send.Should().ThrowAsync<FaultException<WorkFault>>()).Which;
        fault.Data.Should().Be(new WorkFault("jammed"));
    }

    [Fact]
    public async Task A_scoped_handler_that_throws_is_disposed_when_the_send_has_thrown()
    {
        var bus = ScopedHandlerBus();

        var send = () => bus.SendAsync(_key, new FailingDirectWork { Reason = "jammed" });

        await send.Should().ThrowAsync<FaultException<WorkFault>>();
        HandlerStepLog.ReadWhat(_key).Should().Equal("fail", "disposed");
    }

    [Fact]
    public async Task The_bus_validator_refuses_a_direct_command_before_its_handler_runs()
    {
        var bus = ScopedHandlerBus();

        var send = () => bus.SendAsync(_key, new ValidatedDirectWork { Label = "a", Count = 0 });   // [Range] only the bus validator checks

        await send.Should().ThrowAsync<ValidationException>();
        HandlerStepLog.Read(_key).Should().BeEmpty();
    }

    [Fact]
    public async Task The_handler_validator_refuses_a_direct_command_before_its_handler_runs()
    {
        var services = new ServiceCollection().AddScopedCommandHandler<DirectHandlerInvocationCommandHandler>();
        _services = services.BuildServiceProvider();
        var bus = new DirectHandlerInvocationCommandBus(_storeBus, _services);   // no bus validator above it

        var send = () => bus.SendAsync(_key, new ValidatedDirectWork { Label = null });

        await send.Should().ThrowAsync<ValidationException>();
        HandlerStepLog.Read(_key).Should().BeEmpty();
    }

    [Fact]
    public async Task A_direct_command_sent_to_a_named_queue_goes_to_the_store_bus()
    {
        var bus = ScopedHandlerBus();
        var sent = new DirectWork { Label = "a" };
        var queued = new DirectWork { Label = "b" };

        await bus.SendAsync(_key, sent, "program-edit/7");
        await bus.QueueAsync(_key, queued, "program-edit/7");

        _storeBus.Received.Should().Equal(new Received(_key, sent, "program-edit/7"), new Received(_key, queued, "program-edit/7"));
        HandlerStepLog.Read(_key).Should().BeEmpty();
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null) await _services.DisposeAsync();
    }

    private sealed record Received(object RecipientId, object Command, string? Queue);

    /// <summary>The store-backed bus: records every send, with the queue it names.</summary>
    private sealed class RecordingCommandBus : ICommandBus
    {
        private readonly List<Received> _received = new();
        public IReadOnlyList<Received> Received => _received;

        public Task SendAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = false, CancellationToken token = default)
            => Record(recipientId, command, null);

        public Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = true, CancellationToken token = default)
            => Record(recipientId, command, null);

        public Task SendAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = false, CancellationToken token = default)
            => Record(recipientId, command, queue.NameOrThrow());

        public Task QueueAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = true, CancellationToken token = default)
            => Record(recipientId, command, queue.NameOrThrow());

        private Task Record(object recipientId, object command, string? queue)
        {
            _received.Add(new Received(recipientId, command, queue));
            return Task.CompletedTask;
        }

        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
