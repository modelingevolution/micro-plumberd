using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>Group rows: Read/Write tri-state from the role's grants, a tick sends one command, the search.</summary>
public class PermissionGroupRowVmTests : IDisposable
{
    private static readonly PermissionId Place = new("App.PlaceOrder");
    private static readonly PermissionId Cancel = new("App.CancelOrder");
    private static readonly PermissionId Orders = new("App.OrdersModel");
    private static readonly PermissionId Refund = new("App.Refund");
    private static readonly PermissionGroupId Sales = new("Sales");
    private static readonly PermissionGroupId Returns = new("Sales.Returns");

    private readonly ServiceProvider _services;
    private readonly RoleIdentifier _role = RoleIdentifier.New();
    private readonly RoleGrants _grants = new();
    private readonly ICommandBus _bus = Substitute.For<ICommandBus>();
    private readonly PermissionGroupRowVm _sales;

    public PermissionGroupRowVmTests()
    {
        var services = new ServiceCollection();
        services.AddTestApp(PermissionTestServices.NoStore);
        _services = services.BuildServiceProvider();
        var group = new PermissionGroupNode
        {
            Group = Sales,
            Groups = [new PermissionGroupNode { Group = Returns, Groups = [], Permissions = [Node(Refund, PermissionKind.Write)] }],
            Permissions = [Node(Place, PermissionKind.Write), Node(Cancel, PermissionKind.Write), Node(Orders, PermissionKind.Read)]
        };
        _sales = new PermissionGroupRowVm(group, [], _role, _grants, _bus, _services.GetRequiredService<PermissionNames>());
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
        await _sales.TickWrite(null);
        await _bus.Received(1).SendAsync(_role, Arg.Is<GrantGroup>(c => c.Group == Sales && c.Kind == PermissionKind.Write),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        _grants.Set([], [new GroupGrant(Sales, PermissionKind.Write)]);
        await _sales.TickWrite(true);
        await _bus.Received(1).SendAsync(_role, Arg.Is<RevokeGroup>(c => c.Group == Sales && c.Kind == PermissionKind.Write),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _sales.Permissions[0].Tick(false);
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

    private static PermissionNode Node(PermissionId id, PermissionKind kind) => new() { Permission = id, Kind = kind };

    public void Dispose()
    {
        _sales.Dispose();
        _services.Dispose();
    }
}
