using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Unit.Identity;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Integration.Identity;

/// <summary>
/// A command carries its hop: 0 from a door, the parent's hop + 1 from a handler. The permission check runs on hop 0
/// only.
/// </summary>
[TestCategory("Integration")]
public class CommandHopTests(EventStoreServer eventStore) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    public async Task InitializeAsync() => await eventStore.StartInDocker(inMemory: true);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task OnTheStorePath_ADoorCommandIsHop0_AndWhatItsHandlersSendIsHop1And2_AndRuns()
    {
        var (host, bus) = await Start<HopOne>();
        using var disposeHost = host;
        var recipient = Guid.NewGuid().ToString();

        await bus.SendAsync(recipient, new HopOne());

        HandlerStepLog.ReadWhat(recipient).Should().Equal("one:0", "two:1", "three:2");
        await host.StopAsync();
    }

    [Fact]
    public async Task OnTheDirectPath_ADoorCommandIsHop0_AndWhatItsHandlersSendIsHop1And2_AndRuns()
    {
        var (host, bus) = await Start<HopDirectOne>();
        using var disposeHost = host;
        var recipient = Guid.NewGuid().ToString();

        await bus.SendAsync(recipient, new HopDirectOne());

        HandlerStepLog.ReadWhat(recipient).Should().Equal("one:0", "two:1", "three:2");
        await host.StopAsync();
    }

    [Fact]
    public async Task ADoorCommandTheUserDoesNotHold_IsRefused_EvenWhenItsSenderCarriesACorrelationFromElsewhere()
    {
        var (host, bus) = await Start<HopOne>();
        using var disposeHost = host;
        var recipient = Guid.NewGuid().ToString();

        // The sender's context already carries a correlation (a caller can put one there): the command is still sent
        // from a door, at hop 0, and checked.
        using (var sender = OperationContext.GetOrCreate(Flow.Component))
        {
            sender.Context.SetUserId(_user.ToString()).SetCorrelationId(Guid.NewGuid());
            var refused = await bus.Invoking(b => b.SendAsync(recipient, new HopThree()))
                .Should().ThrowAsync<FaultException>();
            refused.Which.Code.Should().Be(403);
        }

        HandlerStepLog.ReadWhat(recipient).Should().BeEmpty();
        await host.StopAsync();
    }

    [Fact]
    public async Task AProcessorsSend_IsHop1_AndRuns_ThoughTheEventCarriesAUserWhoDoesNotHoldIt()
    {
        var (host, bus) = await Start<HopPing>(s =>
        {
            s.AddSingletonEventHandler<HopProcessor>();
            s.AddScopedEventHandler<HopScopedProcessor>();
        });
        using var disposeHost = host;
        var recipient = Guid.NewGuid().ToString();

        await bus.SendAsync(recipient, new HopPing());

        await Until(() => HandlerStepLog.ReadWhat(recipient).Length > 0 && HandlerStepLog.ReadWhat($"{recipient}/scoped").Length > 0);
        HandlerStepLog.ReadWhat(recipient).Should().Equal(new[] { "processed:1" }, "the rented bus keeps the event's context");
        HandlerStepLog.ReadWhat($"{recipient}/scoped").Should().Equal(new[] { "processed:1" }, "a scoped event handler's bus keeps it too");
        await host.StopAsync();
    }

    [Fact]
    public async Task ADoorSend_MadeInsideTheAsyncFlowOfAHandler_IsHop0_AndChecked()
    {
        var (host, bus) = await Start<HopOne>();
        using var disposeHost = host;
        var recipient = Guid.NewGuid().ToString();

        // As when a read model's Given notifies a circuit's view-model, which sends on the circuit's bus: the ambient
        // context is a handler's (hop 0, some user), the bus is a door's.
        using (var handled = OperationContext.GetOrCreate(Flow.EventHandler))
        {
            handled.Context.SetUserId(UserIdentifier.New().ToString()).SetHop(0);
            var refused = await bus.Invoking(b => b.SendAsync(recipient, new HopThree()))
                .Should().ThrowAsync<FaultException>();
            refused.Which.Code.Should().Be(403);
        }

        HandlerStepLog.ReadWhat(recipient).Should().BeEmpty();
        await host.StopAsync();
    }

    [Fact]
    public async Task ASendFromAScopeTheHandlerOpens_IsADoorsSend_Hop0_AndChecked()
    {
        var (host, bus) = await Start<HopFromChildScope>();
        using var disposeHost = host;
        var recipient = Guid.NewGuid().ToString();

        // The handler runs in the sender's call, where the app's callback still finds the person: a bus from a scope the
        // handler opens is a door, so the command is checked, and the person does not hold HopThree.
        var refused = await bus.Invoking(b => b.SendAsync(recipient, new HopFromChildScope()))
            .Should().ThrowAsync<FaultException>();
        refused.Which.Message.Should().Be(PermissionId.Of<HopThree>().ToString());

        HandlerStepLog.ReadWhat(recipient).Should().BeEmpty();
        await host.StopAsync();
    }

    private readonly UserIdentifier _user = UserIdentifier.New();

    /// <summary>A host whose user's one role holds only <typeparamref name="THeld"/>; the bus is a door's (a scope's).</summary>
    private async Task<(IHost Host, ICommandBus Bus)> Start<THeld>(Action<IServiceCollection>? more = null)
    {
        var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                s.AddScopedCommandHandler<HopChainHandler>();
                more?.Invoke(s);
                s.AddPlumberdIdentity((_, _) => Task.FromResult(_user.ToString()));
                s.AddDataProtection();
            })
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var role = RoleIdentifier.New();
        var grants = RoleAggregate.Create(role, "Clerk", "CLERK");
        grants.Grant(PermissionId.Of<THeld>());
        await plumber.SaveNew(grants);
        var membership = AuthorizationUserAggregate.Create(_user);
        membership.AddRole(role);
        await plumber.SaveNew(membership);
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(_user, PermissionId.Of<THeld>()).IsGranted);
        return (host, host.Services.CreateScope().ServiceProvider.GetRequiredService<ICommandBus>());
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            DateTime.UtcNow.Should().BeBefore(deadline);
            await Task.Delay(100);
        }
    }
}
