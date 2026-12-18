using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Blazor;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;
using MicroPlumberd.Services.Identity.Roles;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Unit.Identity;
using MicroPlumberd.Tests.Utils;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Integration.Identity;

/// <summary>The membership commands through the command bus against a real store: appended to the user, folded into the
/// user's roles and permissions.</summary>
[TestCategory("Integration")]
public class UserRolesStoreTests(EventStoreServer eventStore) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    public async Task InitializeAsync() => await eventStore.StartInDocker(inMemory: true);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AddAndRemove_GiveAndTakeARole_OfAUserProvisionedByExternalSignIn()
    {
        using var host = await StartHost();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var accountant = RoleAggregate.Create(RoleIdentifier.New(), "Accountant", "ACCOUNTANT");
        accountant.Grant(PermissionId.Of<CreateBoo>());
        await plumber.SaveNew(accountant);
        var person = await ProvisionedByExternalSignIn(host, "person@example.com");
        var roles = host.Services.GetRequiredService<UserAuthorizationModel>();
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        using var circuit = host.Services.CreateScope();
        var bus = circuit.ServiceProvider.GetRequiredService<ICommandBus>();

        await bus.SendAsync(person, new AddUserToRole { Role = accountant.Id });
        await Until(() => roles.IsInRole(person, accountant.Id) && permissions.For(person, PermissionId.Of<CreateBoo>()).IsGranted);
        roles.RolesOf(person).Contains(accountant.Id).Should().BeTrue("the box of the users page is ticked");

        await bus.SendAsync(person, new RemoveUserFromRole { Role = accountant.Id });
        await Until(() => !roles.IsInRole(person, accountant.Id) && !permissions.For(person, PermissionId.Of<CreateBoo>()).IsGranted);
        roles.RolesOf(person).Contains(accountant.Id).Should().BeFalse();

        (await Appended(plumber, person)).Should().Equal(nameof(AuthorizationUserCreated), nameof(RoleAdded), nameof(RoleRemoved));
        await host.StopAsync();
    }

    private async Task<IHost> StartHost()
    {
        var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                s.AddPlumberdIdentity();
                s.AddDataProtection();
                s.AddUsersList();
            })
            .Build();
        await host.StartAsync();
        return host;
    }

    /// <summary>A user created the way a first Google sign-in creates one (ExternalLogin: CreateAsync, then AddLoginAsync).</summary>
    private static async Task<UserIdentifier> ProvisionedByExternalSignIn(IHost host, string email)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = new User { UserName = email, Email = email };
        (await users.CreateAsync(user)).Succeeded.Should().BeTrue();
        (await users.AddLoginAsync(user, new UserLoginInfo("Google", "google-" + user.Id, "Google"))).Succeeded.Should().BeTrue();
        return UserIdentifier.Parse(user.Id);
    }

    private static Task<List<string>> Appended(IPlumberInstance plumber, UserIdentifier user) =>
        plumber.Client.ReadStreamAsync(Direction.Forwards, $"Authorization-{user}", StreamPosition.Start)
            .Select(e => e.Event.EventType).ToListAsync().AsTask();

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
