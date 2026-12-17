using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Tests.App.Srv;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Tests.Unit;

/// <summary>What a direct handler sees of its sender's operation context, and direct commands whose id is not a Guid or missing.</summary>
public sealed class DirectHandlerInvocationContextTests : IAsyncDisposable
{
    private readonly string _key = Guid.NewGuid().ToString("N");
    private ServiceProvider? _services;

    private ICommandBus Bus()
    {
        var services = new ServiceCollection().AddLogging().AddSingleton<ICommandBus>(NSubstitute.Substitute.For<ICommandBus>()).AddPlumberd();
        services.AddScopedCommandHandler<DirectContextProbeHandler>();
        _services = services.BuildServiceProvider();
        return _services.GetRequiredService<ICommandBus>();
    }

    [Fact]
    public async Task A_sender_with_a_request_context_the_handler_sees_its_flow_and_the_commands_own_correlation_and_causation()
    {
        var bus = Bus();
        using (OperationContext.GetOrCreate(Flow.Request))
            await bus.SendAsync(_key, new DirectContextProbe());
        HandlerStepLog.ReadWhat(_key).Should().Equal("flow Request", "correlation own", "causation own");
    }

    [Fact]
    public async Task A_sender_with_no_context_the_handler_sees_a_component_context_with_the_commands_own_correlation_and_causation()
    {
        var bus = Bus();
        OperationContext.ClearContext();
        await bus.SendAsync(_key, new DirectContextProbe());
        HandlerStepLog.ReadWhat(_key).Should().Equal("flow Component", "correlation own", "causation own");
    }

    [Fact]
    public async Task A_direct_command_with_an_int_id_and_one_with_no_id_run()
    {
        var bus = Bus();
        await bus.SendAsync(_key, new DirectIntIdWork(5));
        await bus.SendAsync(_key, new DirectNoIdWork { Label = "x" });
        HandlerStepLog.ReadWhat(_key).Should().Equal("int id ran", "no id ran");
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null) await _services.DisposeAsync();
    }
}
