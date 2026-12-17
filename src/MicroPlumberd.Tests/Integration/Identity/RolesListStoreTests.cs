using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Blazor;
using MicroPlumberd.Services.Identity.Blazor.Components.Roles;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;
using MicroPlumberd.Services.Identity.Roles;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.Unit.Identity;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Integration.Identity;

/// <summary>The roles list's three commands, sent by its view-model through the store to the handler, which works through RoleManager.</summary>
[TestCategory("Integration")]
public class RolesListStoreTests(EventStoreServer eventStore) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    public async Task InitializeAsync() => await eventStore.StartInDocker(inMemory: true);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task AddRenameDelete_ThroughTheDialogs_ChangeTheList_AndIdentitysRefusalsAreShown()
    {
        var admin = UserIdentifier.New();
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
                s.AddPlumberdIdentity((_, _) => Task.FromResult(admin.ToString()));
                s.AddRolesList();
                s.AddDataProtection();
            })
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var adminRole = RoleIdentifier.New();
        var grants = RoleAggregate.Create(adminRole, "Admins", "ADMINS");
        foreach (var command in new[] { typeof(CreateRole), typeof(RenameRole), typeof(DeleteRole) })
            grants.Grant(PermissionId.Of(command));
        await plumber.SaveNew(grants);
        var membership = AuthorizationUserAggregate.Create(admin);
        membership.AddRole(adminRole);
        await plumber.SaveNew(membership);
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(admin, PermissionId.Of<DeleteRole>()).IsGranted);
        using var scope = host.Services.CreateScope();
        var list = scope.ServiceProvider.GetRequiredService<RolesListVm>();
        var roles = host.Services.GetRequiredService<RolesModel>();

        list.Add.Open();
        await list.Add.Confirm();
        list.Add.Create.Invalid!.ErrorMessage.Should().Be("Role name is required");
        list.Add.Error.Should().Be("Role name is required");

        list.Add.Name = "Clerk";
        await list.Add.Confirm();
        list.Add.Asking.Should().BeFalse();
        await Until(() => list.Rows.Any(r => r.Name == "Clerk"));

        list.Add.Open();
        list.Add.Name = "Clerk";
        await list.Add.Confirm();
        list.Add.Asking.Should().BeTrue();
        list.Add.Create.Fault.Should().BeEquivalentTo(new RoleRefused(["DuplicateRoleName"], "Clerk"));
        list.Add.Error.Should().Be("Role name 'Clerk' is already taken.");

        var clerk = list.Rows.Single(r => r.Name == "Clerk");
        clerk.Rename();
        list.Rename.Name = "Clerk 2";
        await list.Rename.Confirm();
        await Until(() => list.Rows.Any(r => r.Name == "Clerk 2"));
        roles.GetByNormalizedName("CLERK").Should().BeNull();

        list.Rows.Single(r => r.Name == "Clerk 2").Delete();
        await list.Delete.Confirm();
        await Until(() => list.Rows.All(r => r.Name != "Clerk 2"));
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
