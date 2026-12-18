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
        var (host, door) = await Start<HopOne>();
        using var disposeHost = host;
        using var disposeDoor = door;
        var bus = door.ServiceProvider.GetRequiredService<ICommandBus>();
        var recipient = Guid.NewGuid().ToString();

        await bus.SendAsync(recipient, new HopOne());

        HandlerStepLog.ReadWhat(recipient).Should().Equal("one:0", "two:1", "three:2");
        await host.StopAsync();
    }

    [Fact]
    public async Task OnTheDirectPath_ADoorCommandIsHop0_AndWhatItsHandlersSendIsHop1And2_AndRuns()
    {
        var (host, door) = await Start<HopDirectOne>();
        using var disposeHost = host;
        using var disposeDoor = door;
        var bus = door.ServiceProvider.GetRequiredService<ICommandBus>();
        var recipient = Guid.NewGuid().ToString();

        await bus.SendAsync(recipient, new HopDirectOne());

        HandlerStepLog.ReadWhat(recipient).Should().Equal("one:0", "two:1", "three:2");
        await host.StopAsync();
    }

    [Fact]
    public async Task ACommandSentByAHandlerWhoseCommandHasNoGuidId_IsHop1_AndRuns()
    {
        var (host, door) = await Start<HopIntOne>();
        using var disposeHost = host;
        using var disposeDoor = door;
        var bus = door.ServiceProvider.GetRequiredService<ICommandBus>();
        var recipient = Guid.NewGuid().ToString();

        // The handled command starts no correlation (its id is not a Guid), so the one its handler sends starts its own:
        // still internal, hop 1, and the user holds only the outer command.
        await bus.SendAsync(recipient, new HopIntOne(7));

        HandlerStepLog.ReadWhat(recipient).Should().Equal("int:0", "three:1");
        await host.StopAsync();
    }

    [Fact]
    public async Task ADoorCommandTheUserDoesNotHold_IsRefused_EvenWhenItsSenderCarriesACorrelationFromElsewhere()
    {
        var (host, door) = await Start<HopOne>();
        using var disposeHost = host;
        using var disposeDoor = door;
        var bus = door.ServiceProvider.GetRequiredService<ICommandBus>();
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
        var (host, door) = await Start<HopPing>(s =>
        {
            s.AddSingletonEventHandler<HopProcessor>();
            s.AddScopedEventHandler<HopScopedProcessor>();
        });
        using var disposeHost = host;
        using var disposeDoor = door;
        var bus = door.ServiceProvider.GetRequiredService<ICommandBus>();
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
        var (host, door) = await Start<HopOne>();
        using var disposeHost = host;
        using var disposeDoor = door;
        var bus = door.ServiceProvider.GetRequiredService<ICommandBus>();
        var recipient = Guid.NewGuid().ToString();

        // As when a read model's Given notifies a circuit's view-model, which sends on the circuit's bus: the ambient
        // context is a handler's (hop 0, some user), the bus is a door's.
        using (var handled = OperationContext.GetOrCreate(Flow.EventHandler))
        {
            handled.Context.SetUserId(_handlerUser.ToString()).SetHop(0);   // holds HopThree: a refusal means the door's user was asked
            var refused = await bus.Invoking(b => b.SendAsync(recipient, new HopThree()))
                .Should().ThrowAsync<FaultException>();
            refused.Which.Code.Should().Be(403);
        }

        HandlerStepLog.ReadWhat(recipient).Should().BeEmpty();
        await host.StopAsync();
    }

    [Fact]
    public async Task ADoorSend_UnderARequestContextTheAppOpenedWithAUser_IsHop0_AndIsThatUsers()
    {
        var (host, door) = await Start<HopOne>();
        using var disposeHost = host;
        using var disposeDoor = door;
        var bus = door.ServiceProvider.GetRequiredService<ICommandBus>();
        var recipient = Guid.NewGuid().ToString();

        // As a route that acts on behalf of someone: the app opens the request's context and sets the user it acts for,
        // while the callback names the caller (_user, who does not hold HopThree).
        using (var request = OperationContext.GetOrCreate(Flow.Request))
        {
            request.Context.SetUserId(_handlerUser.ToString());
            await bus.SendAsync(recipient, new HopThree());
        }

        HandlerStepLog.Read(recipient).Should().Equal(new HandlerStep("three:0", _handlerUser.Id));
        await host.StopAsync();
    }

    [Fact]
    public async Task ADoorSend_UnderARequestContextTheAppOpenedWithAUserWhoDoesNotHoldIt_IsRefused_ThoughTheCallersUserDoes()
    {
        var (host, door) = await Start<HopThree>();
        using var disposeHost = host;
        using var disposeDoor = door;
        var bus = door.ServiceProvider.GetRequiredService<ICommandBus>();
        var recipient = Guid.NewGuid().ToString();

        // The callback names _user, who holds HopThree; the app acts for a user who holds nothing.
        using (var request = OperationContext.GetOrCreate(Flow.Request))
        {
            request.Context.SetUserId(UserIdentifier.New().ToString());
            var refused = await bus.Invoking(b => b.SendAsync(recipient, new HopThree()))
                .Should().ThrowAsync<FaultException>();
            refused.Which.Code.Should().Be(403);
            refused.Which.GetType().Should().Be(typeof(FaultException), "the permission fault carries no data");
        }

        HandlerStepLog.ReadWhat(recipient).Should().BeEmpty();
        await host.StopAsync();
    }

    private readonly UserIdentifier _user = UserIdentifier.New();
    private readonly UserIdentifier _handlerUser = UserIdentifier.New();

    /// <summary>
    /// A host whose user's one role holds only <typeparamref name="THeld"/>, and a door's scope (its bus is a door's).
    /// <see cref="_handlerUser"/> holds <see cref="HopThree"/>.
    /// </summary>
    private async Task<(IHost Host, IServiceScope Door)> Start<THeld>(Action<IServiceCollection>? more = null)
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
        var handlerRole = RoleIdentifier.New();
        var handlerGrants = RoleAggregate.Create(handlerRole, "Handler", "HANDLER");
        handlerGrants.Grant(PermissionId.Of<HopThree>());
        await plumber.SaveNew(handlerGrants);
        var handlerMembership = AuthorizationUserAggregate.Create(_handlerUser);
        handlerMembership.AddRole(handlerRole);
        await plumber.SaveNew(handlerMembership);
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(_user, PermissionId.Of<THeld>()).IsGranted
                          && permissions.For(_handlerUser, PermissionId.Of<HopThree>()).IsGranted);
        return (host, host.Services.CreateScope());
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
