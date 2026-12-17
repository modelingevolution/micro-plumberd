using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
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
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s => s.AddTestApp(eventStore.GetEventStoreSettings()))
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var role = RoleIdentifier.New();
        var user = UserIdentifier.New();
        await plumber.SaveNew(RoleAggregate.Create(role, "Clerk", "CLERK"));
        var membership = AuthorizationUserAggregate.Create(user);
        membership.AddRole(role);
        await plumber.SaveNew(membership);
        using var scope = host.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        var refused = await bus.Invoking(b => SendAs(user, b, new CreateBoo { Name = "first" }))
            .Should().ThrowAsync<FaultException>();
        refused.Which.Code.Should().Be(403);

        // sent with no user in the operation context: not checked
        await bus.SendAsync(role, new GrantPermission { Permission = PermissionId.Of<CreateBoo>() });
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(user, PermissionId.Of<CreateBoo>()).IsGranted);

        await SendAs(user, bus, new CreateBoo { Name = "second" });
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

    private static async Task SendAs(UserIdentifier user, ICommandBus bus, CreateBoo command)
    {
        using var context = OperationContext.GetOrCreate(Flow.Request);
        context.cx.SetUserId(user.ToString());
        await bus.SendAsync(Guid.NewGuid(), command);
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
