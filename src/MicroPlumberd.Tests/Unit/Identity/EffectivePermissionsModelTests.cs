using System.Text.Json;
using FluentAssertions;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>The effective-permissions fold: users' roles, roles' item and group grants, the app's stored tree.</summary>
public class EffectivePermissionsModelTests
{
    private static readonly PermissionTreeSource App = new(typeof(EffectivePermissionsModelTests).Assembly);
    private static readonly PermissionId PlaceOrder = new("Sales.PlaceOrder");
    private static readonly PermissionId CancelOrder = new("Sales.CancelOrder");
    private static readonly PermissionId OrdersModel = new("Sales.OrdersModel");
    private static readonly PermissionGroupId Sales = new("Sales");

    private readonly EffectivePermissionsModel _model = new(App);
    private readonly UserIdentifier _user = new(Guid.NewGuid());
    private readonly RoleIdentifier _role = RoleIdentifier.New();

    [Fact]
    public async Task ItemGrant_GivesItsUsersThePermission_UntilTheRoleIsRemovedFromTheUser()
    {
        await Tree(new PermissionNode { Permission = PlaceOrder, Kind = PermissionKind.Write });
        await User(new RoleAdded { RoleId = _role });
        await Role(new PermissionGranted { Permission = PlaceOrder });

        _model.For(_user, PlaceOrder).IsGranted.Should().BeTrue();
        _model.For(new UserIdentifier(Guid.NewGuid()), PlaceOrder).IsGranted.Should().BeFalse();

        await User(new RoleRemoved { RoleId = _role });
        _model.For(_user, PlaceOrder).IsGranted.Should().BeFalse();
    }

    [Fact]
    public async Task GroupGrant_CoversItsKindOnly_AndAnItemALaterTreeAddsToTheGroup()
    {
        await Tree(new PermissionNode { Permission = PlaceOrder, Kind = PermissionKind.Write },
            new PermissionNode { Permission = OrdersModel, Kind = PermissionKind.Read });
        await User(new RoleAdded { RoleId = _role });
        await Role(new GroupGranted { Group = Sales, Kind = PermissionKind.Write });

        _model.For(_user, PlaceOrder).IsGranted.Should().BeTrue();
        _model.For(_user, OrdersModel).IsGranted.Should().BeFalse();
        _model.For(_user, CancelOrder).IsGranted.Should().BeFalse();

        await Tree(new PermissionNode { Permission = PlaceOrder, Kind = PermissionKind.Write },
            new PermissionNode { Permission = CancelOrder, Kind = PermissionKind.Write },
            new PermissionNode { Permission = OrdersModel, Kind = PermissionKind.Read });
        _model.For(_user, CancelOrder).IsGranted.Should().BeTrue();

        await Role(new GroupRevoked { Group = Sales, Kind = PermissionKind.Write });
        _model.For(_user, PlaceOrder).IsGranted.Should().BeFalse();
    }

    [Fact]
    public async Task RoleAdded_ToAUser_GivesTheUserTheGrantsTheRoleAlreadyHas()
    {
        await Tree(new PermissionNode { Permission = PlaceOrder, Kind = PermissionKind.Write },
            new PermissionNode { Permission = OrdersModel, Kind = PermissionKind.Read });
        await Role(new PermissionGranted { Permission = PlaceOrder });
        await Role(new GroupGranted { Group = Sales, Kind = PermissionKind.Read });
        _model.For(_user, PlaceOrder).IsGranted.Should().BeFalse();

        await User(new RoleAdded { RoleId = _role });

        _model.For(_user, PlaceOrder).IsGranted.Should().BeTrue();
        _model.For(_user, OrdersModel).IsGranted.Should().BeTrue();
    }

    [Fact]
    public async Task ADeletedRole_StopsGrantingItsUsers()
    {
        await Tree(new PermissionNode { Permission = PlaceOrder, Kind = PermissionKind.Write });
        await User(new RoleAdded { RoleId = _role });
        await Role(new PermissionGranted { Permission = PlaceOrder });
        await Role(new GroupGranted { Group = Sales, Kind = PermissionKind.Write });

        await Role(new RoleDeleted());

        _model.For(_user, PlaceOrder).IsGranted.Should().BeFalse();
    }

    private Task Tree(params PermissionNode[] sales) => Fold($"{PermissionTreeStream.Category}-{App.Name}",
        new PermissionTreeDefined { Groups = [new PermissionGroupNode { Group = Sales, Groups = [], Permissions = sales }], Permissions = [] });

    private Task User(object ev) => Fold($"Authorization-{_user}", ev);

    private Task Role(object ev) => Fold($"Role-{_role}", ev);

    private Task Fold(string stream, object ev) =>
        ((IEventHandler)_model).Handle(new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, stream, JsonDocument.Parse("{}").RootElement), ev);
}
