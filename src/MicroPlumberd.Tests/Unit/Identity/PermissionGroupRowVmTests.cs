using System.Text.Json;
using Bunit;
using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;
using MicroPlumberd.Services.Identity.Blazor;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using NSubstitute;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>Group rows of the role-permissions page: Read/Write tri-state from the role's grants, a tick sends one command, the search.</summary>
public class PermissionGroupRowVmTests : IDisposable
{
    private static readonly PermissionId Place = new("App.PlaceOrder");
    private static readonly PermissionId Cancel = new("App.CancelOrder");
    private static readonly PermissionId Orders = new("App.OrdersModel");
    private static readonly PermissionId Refund = new("App.Refund");
    private static readonly PermissionGroupId Sales = new("Sales");
    private static readonly PermissionGroupId Returns = new("Sales.Returns");

    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;
    private readonly RoleIdentifier _role = RoleIdentifier.New();
    private readonly RoleIdentifier _adminRole = RoleIdentifier.New();
    private readonly UserIdentifier _admin = new(Guid.NewGuid());
    private readonly RoleGrants _grants;
    private readonly ICommandBus _bus = Substitute.For<ICommandBus>();
    private readonly PermissionGroupRowVm _sales;

    public PermissionGroupRowVmTests()
    {
        // The product's registrations; only the circuit's bus is a substitute.
        var services = new ServiceCollection();
        services.AddTestApp(PermissionTestServices.NoStore);
        services.AddPlumberdIdentity((_, _) => Task.FromResult(_admin.ToString()), _ => new ValueTask<Flow>(Flow.Component));
        services.AddRolePermissionsPage();
        services.AddScoped(_ => _bus);
        _services = services.BuildServiceProvider();
        var app = _services.GetRequiredService<PermissionTreeSource>();
        Fold(_services.GetRequiredService<PermissionTreeModel>(), $"{PermissionTreeStream.Category}-{app.Name}", new PermissionTreeDefined
        {
            Groups =
            [
                new PermissionGroupNode
                {
                    Group = Sales,
                    Groups = [new PermissionGroupNode { Group = Returns, Groups = [], Permissions = [Node(Refund, PermissionKind.Write)] }],
                    Permissions = [Node(Place, PermissionKind.Write), Node(Cancel, PermissionKind.Write), Node(Orders, PermissionKind.Read)]
                }
            ],
            Permissions = []
        });
        Fold(_services.GetRequiredService<RolesModel>(), $"Role-{_role}", new RoleCreated { Name = "Accountant", NormalizedName = "ACCOUNTANT" });
        // The signed-in user may send the page's four commands.
        Fold(_services.GetRequiredService<EffectivePermissionsModel>(), $"Authorization-{_admin}", new RoleAdded { RoleId = _adminRole });
        foreach (var command in new[] { typeof(GrantPermission), typeof(RevokePermission), typeof(GrantGroup), typeof(RevokeGroup) })
            Fold(_services.GetRequiredService<EffectivePermissionsModel>(), $"Role-{_adminRole}", new PermissionGranted { Permission = PermissionId.Of(command) });
        _grants = _services.GetRequiredService<RoleGrantsModel>().Of(_role);
        _scope = _services.CreateScope();
        var page = _scope.ServiceProvider.GetRequiredService<RolePermissionsVm>();
        page.Open(_role);
        _sales = page.Groups[0];
    }

    [Fact]
    public void ReadAndWrite_FollowTheGrants_NoneSomeAllAndTheGroupGrant()
    {
        var changed = new List<string?>();
        _sales.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        (_sales.Read, _sales.Write).Should().Be((false, false));

        _grants.Set([Place], []);
        _sales.Write.Should().BeNull();
        _sales.Read.Should().BeFalse();
        _sales.Groups[0].Write.Should().BeFalse();
        changed.Should().Contain(nameof(PermissionGroupRowVm.Write));

        _grants.Set([Place, Cancel, Refund], []);
        _sales.Write.Should().BeTrue();

        _grants.Set([], [new GroupGrant(Sales, PermissionKind.Write)]);
        _sales.Write.Should().BeTrue();
        _sales.Read.Should().BeFalse();
        _sales.Groups[0].Write.Should().BeTrue();
        _sales.Groups[0].Permissions[0].IsGranted.Should().BeTrue();
        _sales.Permissions.Single(p => p.Permission == Orders).IsGranted.Should().BeFalse();
    }

    [Fact]
    public async Task Ticks_GrantAnUngrantedGroup_RevokeAGrantedOne_AndAnItemUntickRevokesIt()
    {
        await _sales.PressWrite();
        await _bus.Received(1).SendAsync(_role, Arg.Is<GrantGroup>(c => c.Group == Sales && c.Kind == PermissionKind.Write),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        _grants.Set([], [new GroupGrant(Sales, PermissionKind.Write)]);
        await _sales.PressWrite();
        await _bus.Received(1).SendAsync(_role, Arg.Is<RevokeGroup>(c => c.Group == Sales && c.Kind == PermissionKind.Write),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _sales.Permissions[0].Press();
        await _bus.Received(1).SendAsync(_role, Arg.Is<RevokePermission>(c => c.Permission == Place),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Search_ShowsTheMatchingItemsWithTheirGroupsExpanded()
    {
        _sales.ApplyFilter("refund").Should().BeTrue();

        _sales.IsExpanded.Should().BeTrue();
        _sales.Groups[0].IsVisible.Should().BeTrue();
        _sales.Groups[0].Permissions[0].IsVisible.Should().BeTrue();
        _sales.Permissions.Should().OnlyContain(p => !p.IsVisible);

        _sales.ApplyFilter("nothing like it").Should().BeFalse();
        _sales.IsVisible.Should().BeFalse();

        _sales.ApplyFilter("");
        _sales.Permissions.Should().OnlyContain(p => p.IsVisible);
    }

    [Fact]
    public async Task AGroupCheckedThroughItsItems_OrThroughAGroupAbove_IsUntickedWithARevoke()
    {
        _grants.Set([Place, Cancel, Refund], []);
        await _sales.PressWrite();
        await _bus.Received(1).SendAsync(_role, Arg.Is<RevokeGroup>(c => c.Group == Sales && c.Kind == PermissionKind.Write),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        _grants.Set([], [new GroupGrant(Sales, PermissionKind.Write)]);
        await _sales.Groups[0].PressWrite();
        await _bus.Received(1).SendAsync(_role, Arg.Is<RevokeGroup>(c => c.Group == Returns && c.Kind == PermissionKind.Write),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        await _bus.DidNotReceive().SendAsync(_role, Arg.Any<GrantGroup>(),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ATick_IsEnabled_WhenTheSignedInUserMaySendItsCommand_AndDisabledWhenNot()
    {
        _sales.TickWrite.CanExecute.Should().BeTrue();
        _sales.Permissions[0].Tick.CanExecute.Should().BeTrue();

        // A user whose roles hold no grant or revoke command: the page opened for them has every tick disabled.
        using var scope = _services.CreateScope();
        Fold(_services.GetRequiredService<EffectivePermissionsModel>(), $"Role-{_adminRole}", new PermissionRevoked { Permission = PermissionId.Of<GrantGroup>() });
        Fold(_services.GetRequiredService<EffectivePermissionsModel>(), $"Role-{_adminRole}", new PermissionRevoked { Permission = PermissionId.Of<GrantPermission>() });
        var page = scope.ServiceProvider.GetRequiredService<RolePermissionsVm>();
        page.Open(_role);

        page.Groups[0].TickWrite.CanExecute.Should().BeFalse("the group is not granted: its tick sends GrantGroup, which the user lacks");
        page.Groups[0].Permissions[0].Tick.CanExecute.Should().BeFalse("the item is not granted: its tick sends GrantPermission");
        _grants.Set([Place], []);
        page.Groups[0].Permissions[0].Tick.CanExecute.Should().BeTrue("a granted item's tick sends RevokePermission, which the user holds");
    }

    [Fact]
    public async Task ARenderedTick_SendsOneCommandPerClick_AndIsDisabledWithoutAccess()
    {
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddMudServices();
        var place = _sales.Permissions[0];
        var row = ctx.Render(b =>
        {
            b.OpenElement(0, "table");
            b.OpenElement(1, "tbody");
            b.OpenComponent<PermissionRow>(2);
            b.AddAttribute(3, nameof(PermissionRow.Vm), place);
            b.CloseComponent();
            b.CloseElement();
            b.CloseElement();
        });

        await row.InvokeAsync(() => row.Find("input[type=checkbox]").Click());

        await _bus.Received(1).SendAsync(_role, Arg.Is<GrantPermission>(c => c.Permission == Place),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        row.Find("input[type=checkbox]").HasAttribute("disabled").Should().BeFalse();

        Fold(_services.GetRequiredService<EffectivePermissionsModel>(), $"Role-{_adminRole}", new PermissionRevoked { Permission = PermissionId.Of<GrantPermission>() });
        using var scope = _services.CreateScope();
        var page = scope.ServiceProvider.GetRequiredService<RolePermissionsVm>();
        page.Open(_role);
        var denied = ctx.Render(b =>
        {
            b.OpenElement(0, "table");
            b.OpenElement(1, "tbody");
            b.OpenComponent<PermissionRow>(2);
            b.AddAttribute(3, nameof(PermissionRow.Vm), page.Groups[0].Permissions[1]);
            b.CloseComponent();
            b.CloseElement();
            b.CloseElement();
        });
        denied.Find("input[type=checkbox]").HasAttribute("disabled").Should().BeTrue();
    }

    private static PermissionNode Node(PermissionId id, PermissionKind kind) => new() { Permission = id, Kind = kind };

    private static void Fold(object model, string stream, object ev) =>
        ((IEventHandler)model).Handle(new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, stream, JsonDocument.Parse("{}").RootElement), ev)
            .GetAwaiter().GetResult();

    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
    }
}
