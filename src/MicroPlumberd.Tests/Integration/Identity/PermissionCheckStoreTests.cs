using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.App.WorkflowDomain;
using MicroPlumberd.Tests.Unit.Identity;
using MicroPlumberd.Tests.Utils;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Integration.Identity;

/// <summary>
/// The permission check before every command handler, and the Administrator seed grant, against a real store
/// (epic 169 happy path 3).
/// </summary>
[TestCategory("Integration")]
public class PermissionCheckStoreTests(EventStoreServer eventStore) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private static readonly TimeSpan Cap = TimeSpan.FromSeconds(90);

    public async Task InitializeAsync() => await eventStore.StartInDocker(inMemory: true);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ACommandOfAUserWithoutItsPermission_IsRefusedWith403_AndRunsOnceTheRoleHoldsIt()
    {
        var user = UserIdentifier.New();
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                // the product's user stamping: every command sent through the bus carries this user
                s.AddPlumberdIdentity((_, _) => Task.FromResult(user.ToString()));
                s.AddDataProtection();
            })
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var role = RoleIdentifier.New();
        await plumber.SaveNew(RoleAggregate.Create(role, "Clerk", "CLERK"));
        var membership = AuthorizationUserAggregate.Create(user);
        membership.AddRole(role);
        await plumber.SaveNew(membership);
        using var scope = host.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        var refused = await bus.Invoking(b => b.SendAsync(Guid.NewGuid(), new CreateBoo { Name = "first" }))
            .Should().ThrowAsync<FaultException>();
        refused.Which.Code.Should().Be(403);

        var grants = await plumber.Get<RoleAggregate>(role);
        grants.Grant(PermissionId.Of<CreateBoo>());
        await plumber.SaveChanges(grants);
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(user, PermissionId.Of<CreateBoo>()).IsGranted);

        await bus.SendAsync(Guid.NewGuid(), new CreateBoo { Name = "second" });
        await host.StopAsync();
    }

    [Fact]
    public async Task ACommandSentByAHandler_IsNotChecked_SoAUserHoldingOnlyTheOuterCommandRunsTheWorkflow()
    {
        var user = UserIdentifier.New();
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                s.AddScopedCommandHandler<StartWorkflowHandler>();
                s.AddSingletonCommandHandler<CompleteWorkflowHandler>();
                s.AddPlumberdIdentity((_, _) => Task.FromResult(user.ToString()));
                s.AddDataProtection();
            })
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var role = RoleIdentifier.New();
        var grants = RoleAggregate.Create(role, "Clerk", "CLERK");
        grants.Grant(PermissionId.Of<StartWorkflow>());
        await plumber.SaveNew(grants);
        var membership = AuthorizationUserAggregate.Create(user);
        membership.AddRole(role);
        await plumber.SaveNew(membership);
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(user, PermissionId.Of<StartWorkflow>()).IsGranted);
        using var scope = host.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        // StartWorkflowHandler sends CompleteWorkflow, which the role does not hold: it runs, because a handler sent it.
        await bus.SendAsync(Guid.NewGuid(), new StartWorkflow { Name = "outer only" });

        // The same CompleteWorkflow sent by the user through the door is checked.
        var refused = await bus.Invoking(b => b.SendAsync(Guid.NewGuid(), new CompleteWorkflow { Name = "door" }))
            .Should().ThrowAsync<FaultException>();
        refused.Which.Code.Should().Be(403);
        await host.StopAsync();
    }

    [Fact]
    public async Task ADirectCommandSentByADirectHandler_IsNotChecked_LikeOnTheStorePath()
    {
        var user = UserIdentifier.New();
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                s.AddScopedCommandHandler<DirectChainHandler>();
                s.AddPlumberdIdentity((_, _) => Task.FromResult(user.ToString()));
                s.AddDataProtection();
            })
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var role = RoleIdentifier.New();
        var grants = RoleAggregate.Create(role, "Clerk", "CLERK");
        grants.Grant(PermissionId.Of<DirectChainOuter>());
        await plumber.SaveNew(grants);
        var membership = AuthorizationUserAggregate.Create(user);
        membership.AddRole(role);
        await plumber.SaveNew(membership);
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(user, PermissionId.Of<DirectChainOuter>()).IsGranted);
        using var scope = host.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();
        var recipient = Guid.NewGuid().ToString();

        // The outer handler sends DirectChainInner, which the role does not hold: it runs, because a handler sent it.
        await bus.SendAsync(recipient, new DirectChainOuter());
        HandlerStepLog.ReadWhat(recipient).Should().Equal("inner");

        // The same DirectChainInner sent by the user through the door is checked.
        var refused = await bus.Invoking(b => b.SendAsync(recipient, new DirectChainInner()))
            .Should().ThrowAsync<FaultException>();
        refused.Which.Code.Should().Be(403);
        await host.StopAsync();
    }

    [Fact]
    public async Task DirectCommandsWithAnIntIdOrNoId_SentByAHandler_Run()
    {
        var user = UserIdentifier.New();
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                s.AddScopedCommandHandler<DirectChainHandler>();
                s.AddScopedCommandHandler<DirectContextProbeHandler>();
                s.AddPlumberdIdentity((_, _) => Task.FromResult(user.ToString()));
                s.AddDataProtection();
            })
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var role = RoleIdentifier.New();
        var grants = RoleAggregate.Create(role, "Clerk", "CLERK");
        grants.Grant(PermissionId.Of<DirectIdlessChain>());
        await plumber.SaveNew(grants);
        var membership = AuthorizationUserAggregate.Create(user);
        membership.AddRole(role);
        await plumber.SaveNew(membership);
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(user, PermissionId.Of<DirectIdlessChain>()).IsGranted);
        using var scope = host.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();
        var recipient = Guid.NewGuid().ToString();

        await bus.SendAsync(recipient, new DirectIdlessChain());

        HandlerStepLog.ReadWhat(recipient).Should().Equal("int id ran", "no id ran");
        await host.StopAsync();
    }

    [Fact]
    public async Task TheAdministratorSeedGrant_IsAppendedOnce_AcrossTwoStarts()
    {
        for (var start = 0; start < 2; start++)
        {
            using var host = SeededHost();
            await host.StartAsync();
            await host.Services.GetRequiredService<IdentityInitializerService>().Completed.WaitAsync(Cap);
            await host.StopAsync();
        }

        using var reader = SeededHost();
        using var scope = reader.Services.CreateScope();
        await reader.StartAsync();
        await reader.Services.GetRequiredService<IdentityInitializerService>().Completed.WaitAsync(Cap);
        var administrator = await scope.ServiceProvider.GetRequiredService<RoleManager<Role>>().FindByNameAsync("Administrator");
        var granted = new List<GroupGranted>();
        await foreach (var (ev, _) in reader.Services.GetRequiredService<IPlumberInstance>()
                           .ReadEventsOfType<GroupGranted>($"Role-{administrator!.Id}"))
            granted.Add(ev);
        await reader.StopAsync();

        granted.Should().BeEquivalentTo([
            new GroupGranted { Group = new PermissionGroupId("Domain"), Kind = PermissionKind.Read },
            new GroupGranted { Group = new PermissionGroupId("Domain"), Kind = PermissionKind.Write }]);
    }

    [Fact]
    public async Task TheAdministratorSeedGrant_AlsoGrantsThePermissionsAtTheRoot_OnceAcrossTwoStarts()
    {
        var user = UserIdentifier.New();
        for (var start = 0; start < 2; start++)
        {
            using var host = SeededHost();
            await host.StartAsync();
            await host.Services.GetRequiredService<IdentityInitializerService>().Completed.WaitAsync(Cap);
            using var scope = host.Services.CreateScope();
            var administrator = await scope.ServiceProvider.GetRequiredService<RoleManager<Role>>().FindByNameAsync("Administrator");
            var plumber = host.Services.GetRequiredService<IPlumberInstance>();
            if (start == 0)
            {
                var membership = AuthorizationUserAggregate.Create(user);
                membership.AddRole(RoleIdentifier.Parse(administrator!.Id));
                await plumber.SaveNew(membership);
                var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
                await Until(() => permissions.For(user, PermissionId.Of<RefineBoo>()).IsGranted);
            }
            else
            {
                var granted = new List<PermissionId>();
                await foreach (var (ev, _) in plumber.ReadEventsOfType<PermissionGranted>($"Role-{administrator!.Id}"))
                    granted.Add(ev.Permission);
                granted.Should().OnlyHaveUniqueItems()
                    .And.Contain([PermissionId.Of<RefineBoo>(), PermissionId.Of<ValidateBoo>()])
                    .And.NotContain(PermissionId.Of<CreateBoo>(), "CreateBoo sits in a group the role already holds");
            }
            await host.StopAsync();
        }
    }

    private IHost SeededHost() =>
        Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                s.AddPlumberdIdentity();
                s.AddDataProtection();
                s.AddIdentitySeed(seed => seed.Role("Administrator").GrantAllGroups("Administrator"));
            })
            .Build();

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
