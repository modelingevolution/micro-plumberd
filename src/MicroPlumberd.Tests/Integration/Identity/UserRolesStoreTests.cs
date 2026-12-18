using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Blazor;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.Roles;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Domain;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Unit.Identity;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Integration.Identity;

/// <summary>The membership commands through the command bus against a real store: appended to the user, folded into the user's permissions.</summary>
[TestCategory("Integration")]
public class UserRolesStoreTests(EventStoreServer eventStore) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    public async Task InitializeAsync() => await eventStore.StartInDocker(inMemory: true);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AddAndRemove_AppendRoleAddedAndRoleRemoved_ToTheUser_AndTheUserHoldsTheRolesGrantsBetween()
    {
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                s.AddPlumberdIdentity();
                s.AddUsersList();
            })
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var accountant = RoleAggregate.Create(RoleIdentifier.New(), "Accountant", "ACCOUNTANT");
        accountant.Grant(PermissionId.Of<CreateBoo>());
        await plumber.SaveNew(accountant);
        var user = UserIdentifier.New();
        await plumber.SaveNew(AuthorizationUserAggregate.Create(user));
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        using var scope = host.Services.CreateScope();
        var bus = scope.ServiceProvider.GetRequiredService<ICommandBus>();

        await bus.SendAsync(user, new AddUserToRole { Role = accountant.Id });
        await Until(() => permissions.For(user, PermissionId.Of<CreateBoo>()).IsGranted);
        await bus.SendAsync(user, new RemoveUserFromRole { Role = accountant.Id });
        await Until(() => !permissions.For(user, PermissionId.Of<CreateBoo>()).IsGranted);

        var appended = await plumber.Client.ReadStreamAsync(Direction.Forwards, $"Authorization-{user}", StreamPosition.Start)
            .Select(e => e.Event.EventType).ToListAsync();
        appended.Should().Equal(nameof(AuthorizationUserCreated), nameof(RoleAdded), nameof(RoleRemoved));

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
