using System.Collections.ObjectModel;
using System.Reflection;
using System.Text.Json;
using Bunit;
using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Blazor;
using MicroPlumberd.Services.Identity.Blazor.Components.Users;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;
using MicroPlumberd.Services.Identity.Roles;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using NSubstitute;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>The users page (epic 169 mockup "users"): a row per user, a column per role, a tick sends the membership command to the user.</summary>
public class UsersListVmTests : IDisposable
{
    private readonly UserIdentifier _admin = new(Guid.NewGuid());
    private readonly UserIdentifier _clerk = new(Guid.NewGuid());
    private readonly RoleIdentifier _adminRole = RoleIdentifier.New();
    private readonly RoleIdentifier _accountant = RoleIdentifier.New();
    private readonly ICommandBus _bus = Substitute.For<ICommandBus>();
    private readonly List<ServiceProvider> _providers = [];
    private readonly IServiceProvider _services;
    private readonly UsersListVm _list;

    public UsersListVmTests()
    {
        _services = Services(_admin);
        _list = _services.GetRequiredService<UsersListVm>();
    }

    [Fact]
    public async Task TickingAccountant_ForAUser_SendsAddUserToRole_ToThatUser()
    {
        var cell = Clerk().Cell(Role(_accountant));
        cell.IsMember.Should().BeFalse();
        cell.Tick.CanExecute.Should().BeTrue();

        await cell.Press();

        await _bus.Received(1).SendAsync(_clerk, Arg.Is<AddUserToRole>(c => c.Role == _accountant),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheTick_FollowsRoleAdded_AndATickedBoxSendsRemoveUserFromRole()
    {
        var cell = Clerk().Cell(Role(_accountant));
        var changed = new List<string?>();
        cell.Membership.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Fold<UserAuthorizationModel>($"Authorization-{_clerk}", new RoleAdded { RoleId = _accountant });

        changed.Should().Equal(nameof(UserRoles.Roles));
        cell.IsMember.Should().BeTrue();
        cell.Tick.Should().BeSameAs(cell.Remove);
        await cell.Press();
        await _bus.Received(1).SendAsync(_clerk, Arg.Is<RemoveUserFromRole>(c => c.Role == _accountant),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void RowsAndColumns_FollowTheReadModels()
    {
        _list.Rows.Select(r => (r.UserName, r.Email)).Should().Equal(("admin", "admin@example.com"), ("clerk", "clerk@example.com"));
        _list.Roles.Select(r => r.Name).Should().Equal("Administrator", "Accountant");

        var auditor = RoleIdentifier.New();
        Fold<RolesModel>($"Role-{auditor}", new RoleCreated { Name = "Auditor", NormalizedName = "AUDITOR" });
        AddUser(new UserIdentifier(Guid.NewGuid()), "auditor");

        _list.Roles.Select(r => r.Name).Should().Equal("Administrator", "Accountant", "Auditor");
        _list.Rows.Select(r => r.UserName).Should().Equal("admin", "clerk", "auditor");
    }

    [Fact]
    public void AUserWithoutTheCommand_SeesTheTickDisabled()
    {
        var list = Services(_clerk).GetRequiredService<UsersListVm>();

        list.Rows.Single(r => r.UserName == "admin").Cell(Role(_accountant)).Tick.CanExecute.Should().BeFalse();
    }

    [Fact]
    public void TheAdministrator_TicksAccountantForTheClerk_OnTheRenderedPage_AndAddUserToRoleIsSent()
    {
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddMudServices();
        var view = ctx.RenderComponent<UsersList>(p => p.Add(c => c.Vm, _list));
        view.FindAll("[data-testid=role-column]").Select(c => c.TextContent).Should().Equal("Administrator", "Accountant");
        view.FindAll("[data-testid=user-row]").Should().HaveCount(2);
        view.Find("[data-testid=users-count]").TextContent.Should().Be("2 users");

        view.Find("[data-testid=user-role][aria-label='Accountant for clerk']").Click();

        _bus.Received(1).SendAsync(_clerk, Arg.Is<AddUserToRole>(c => c.Role == _accountant),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ClosingThePage_LeavesNoHandlerOnTheSingletonReadModels()
    {
        var roles = _services.GetRequiredService<RolesModel>().Items;
        var users = _services.GetRequiredService<UsersModel>().Items;
        var clerkRoles = _services.GetRequiredService<UserAuthorizationModel>().RolesOf(_clerk);
        var before = (Handlers(roles), Handlers(users), Handlers(clerkRoles));

        using var scope = _services.GetRequiredService<IServiceScopeFactory>().CreateScope();
        var page = scope.ServiceProvider.GetRequiredService<UsersListVm>();
        var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddMudServices();
        ctx.RenderComponent<UsersList>(p => p.Add(c => c.Vm, page));
        (Handlers(roles), Handlers(users), Handlers(clerkRoles)).Should().Be((before.Item1 + 1, before.Item2 + 1, before.Item3 + 2),
            "control: the open page observes the roles and the users through its views, and each of the clerk's two ticks his roles");

        ctx.Dispose();
        page.Dispose();

        (Handlers(roles), Handlers(users), Handlers(clerkRoles)).Should().Be(before);
    }

    private static int Handlers<T>(ReadOnlyObservableCollection<T> items) =>
        Handlers(items, typeof(ReadOnlyObservableCollection<T>), "CollectionChanged");

    private static int Handlers(UserRoles roles) => Handlers(roles, typeof(UserRoles), nameof(UserRoles.PropertyChanged));

    private static int Handlers(object source, Type declaring, string eventField) =>
        (declaring.GetField(eventField, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(source) as Delegate)?
            .GetInvocationList().Length ?? 0;

    private UserRowVm Clerk() => _list.Rows.Single(r => r.UserName == "clerk");

    private Role Role(RoleIdentifier id) => _list.Roles.Single(r => r.Id == id.ToString());

    /// <summary>The product's registrations for a circuit of <paramref name="signedIn"/>; only the circuit's bus is a substitute.</summary>
    private IServiceProvider Services(UserIdentifier signedIn)
    {
        var services = new ServiceCollection();
        services.AddTestApp(PermissionTestServices.NoStore);
        services.AddPlumberdIdentity((_, _) => Task.FromResult(signedIn.ToString()), _ => new ValueTask<Flow>(Flow.Component));
        services.AddUsersList();
        services.AddScoped(_ => _bus);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);

        var models = new Models(provider);
        models.Fold<RolesModel>($"Role-{_adminRole}", new RoleCreated { Name = "Administrator", NormalizedName = "ADMINISTRATOR" });
        models.Fold<RolesModel>($"Role-{_accountant}", new RoleCreated { Name = "Accountant", NormalizedName = "ACCOUNTANT" });
        models.AddUser(_admin, "admin");
        models.AddUser(_clerk, "clerk");
        models.Fold<EffectivePermissionsModel>($"Authorization-{_admin}", new RoleAdded { RoleId = _adminRole });
        foreach (var command in new[] { typeof(AddUserToRole), typeof(RemoveUserFromRole) })
            models.Fold<EffectivePermissionsModel>($"Role-{_adminRole}", new PermissionGranted { Permission = PermissionId.Of(command) });
        _current ??= models;
        return provider.CreateScope().ServiceProvider;
    }

    private Models? _current;

    private void Fold<TModel>(string stream, object ev) where TModel : notnull => _current!.Fold<TModel>(stream, ev);

    private void AddUser(UserIdentifier user, string name) => _current!.AddUser(user, name);

    private sealed class Models(IServiceProvider services)
    {
        public void AddUser(UserIdentifier user, string name)
        {
            Fold<UsersModel>($"UserProfile-{user}", new UserProfileCreated
                { UserName = name, NormalizedUserName = name.ToUpperInvariant(), Email = $"{name}@example.com", NormalizedEmail = $"{name}@EXAMPLE.COM" });
            Fold<UserAuthorizationModel>($"Authorization-{user}", new AuthorizationUserCreated());
        }

        public void Fold<TModel>(string stream, object ev) where TModel : notnull =>
            ((IEventHandler)services.GetRequiredService<TModel>())
                .Handle(new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, stream, JsonDocument.Parse("{}").RootElement), ev)
                .GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _list.Dispose();
        foreach (var provider in _providers) provider.Dispose();
    }
}
