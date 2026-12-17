using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Domain;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Unit.Identity;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Integration.Identity;

/// <summary>Grant commands through the command bus against a real store: stored on the role, folded by the read model.</summary>
[TestCategory("Integration")]
public class RoleGrantsStoreTests(EventStoreServer eventStore) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    public async Task InitializeAsync() => await eventStore.StartInDocker(inMemory: true);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GrantCommands_AreStoredOnTheRole_AndTheModelFoldsThem()
    {
        using var host = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder()
            .ConfigureServices(s => s.AddTestApp(eventStore.GetEventStoreSettings()))
            .Build();
        await host.StartAsync();
        await host.Services.Writer().ExecuteTask!;
        var tree = host.Services.GetRequiredService<PermissionTreeModel>();
        await Until(() => tree.Tree.Groups.Count > 0);

        var role = RoleIdentifier.New();
        await host.Services.GetRequiredService<IPlumberInstance>().SaveNew(RoleAggregate.Create(role, "Accountant", "ACCOUNTANT"));
        using var scope = host.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        // Domain > Domain.Foo holds FooModel (Read) and CreateBoo (Write)
        await bus.SendAsync(role, new GrantPermission { Permission = PermissionId.Of<CreateBoo>() });
        await bus.SendAsync(role, new GrantGroup { Group = new PermissionGroupId("Domain"), Kind = PermissionKind.Read });
        var grants = host.Services.GetRequiredService<RoleGrantsModel>().Of(role);
        await Until(() => grants.Groups.Count == 1);
        grants.Permissions.Should().Equal(PermissionId.Of<CreateBoo>());

        await bus.SendAsync(role, new RevokePermission { Permission = PermissionId.Of<FooModel>() });
        await Until(() => grants.Groups.Count == 0);
        grants.Permissions.Should().Equal(PermissionId.Of<CreateBoo>());

        await host.StopAsync();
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
