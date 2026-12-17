using FluentAssertions;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>The role's four grant events, and unticking an item or a group inside a granted group.</summary>
public class RoleGrantsTests
{
    private static readonly PermissionId Place = new("App.PlaceOrder");
    private static readonly PermissionId Cancel = new("App.CancelOrder");
    private static readonly PermissionId Orders = new("App.OrdersModel");
    private static readonly PermissionId Refund = new("App.Refund");
    private static readonly PermissionGroupId Sales = new("Sales");
    private static readonly PermissionGroupId Returns = new("Sales.Returns");

    // Sales: PlaceOrder (W), CancelOrder (W), OrdersModel (R); Sales.Returns: Refund (W)
    private static readonly PermissionTreeDefined Tree = new()
    {
        Groups =
        [
            new PermissionGroupNode
            {
                Group = Sales,
                Groups = [new PermissionGroupNode { Group = Returns, Groups = [], Permissions = [Write(Refund)] }],
                Permissions = [Write(Place), Write(Cancel), new PermissionNode { Permission = Orders, Kind = PermissionKind.Read }]
            }
        ],
        Permissions = []
    };

    [Fact]
    public void GrantAndRevoke_ItemAndGroup_AppendTheirEvents_AGroupRevokeCoveringEverythingOfItsKindUnderIt()
    {
        var role = NewRole();

        role.Grant(Place);
        role.Grant(Sales, PermissionKind.Read);
        role.Revoke(Sales, PermissionKind.Read, Tree);
        role.Revoke(Place, Tree);

        role.PendingEvents.Skip(1).Should().BeEquivalentTo(new object[]
        {
            new PermissionGranted { Permission = Place },
            new GroupGranted { Group = Sales, Kind = PermissionKind.Read },
            new GroupRevoked { Group = Sales, Kind = PermissionKind.Read },
            new GroupRevoked { Group = Returns, Kind = PermissionKind.Read },
            new PermissionRevoked { Permission = Orders },
            new PermissionRevoked { Permission = Place }
        }, o => o.RespectingRuntimeTypes());
    }

    [Fact]
    public void RevokeItem_InsideAGrantedGroup_ReplacesTheGroupByTheOtherItemsOfThatKind()
    {
        var role = NewRole();
        role.Grant(Sales, PermissionKind.Write);
        role.Grant(Sales, PermissionKind.Read);
        var before = role.PendingEvents.Count;

        role.Revoke(Place, Tree);

        role.PendingEvents.Skip(before).Should().Equal(
            new GroupRevoked { Group = Sales, Kind = PermissionKind.Write },
            new PermissionGranted { Permission = Cancel },
            new PermissionGranted { Permission = Refund },
            new PermissionRevoked { Permission = Place });

        // The Write grant of Sales is gone, so a second untick revokes only that item.
        var afterFirst = role.PendingEvents.Count;
        role.Revoke(Cancel, Tree);
        role.PendingEvents.Skip(afterFirst).Should().Equal(new PermissionRevoked { Permission = Cancel });
    }

    [Fact]
    public void RevokeGroup_AfterItsItemsWereGrantedOneByOne_RevokesEachItem()
    {
        var role = NewRole();
        role.Grant(Place);
        role.Grant(Cancel);
        role.Grant(Refund);
        var before = role.PendingEvents.Count;

        role.Revoke(Sales, PermissionKind.Write, Tree);

        role.PendingEvents.Skip(before).Should().BeEquivalentTo(new object[]
        {
            new GroupRevoked { Group = Sales, Kind = PermissionKind.Write },
            new GroupRevoked { Group = Returns, Kind = PermissionKind.Write },
            new PermissionRevoked { Permission = Place },
            new PermissionRevoked { Permission = Cancel },
            new PermissionRevoked { Permission = Refund }
        }, o => o.RespectingRuntimeTypes());
    }

    [Fact]
    public void RevokeSubGroup_UnderAGrantedParent_ReplacesTheParentByItsOtherItemsOfThatKind()
    {
        var role = NewRole();
        role.Grant(Sales, PermissionKind.Write);
        role.Grant(Sales, PermissionKind.Read);
        var before = role.PendingEvents.Count;

        role.Revoke(Returns, PermissionKind.Write, Tree);

        role.PendingEvents.Skip(before).Should().BeEquivalentTo(new object[]
        {
            new GroupRevoked { Group = Sales, Kind = PermissionKind.Write },
            new PermissionGranted { Permission = Place },
            new PermissionGranted { Permission = Cancel },
            new GroupRevoked { Group = Returns, Kind = PermissionKind.Write },
            new PermissionRevoked { Permission = Refund }
        }, o => o.RespectingRuntimeTypes());
    }

    private static RoleAggregate NewRole() => RoleAggregate.Create(RoleIdentifier.New(), "Accountant", "ACCOUNTANT");

    private static PermissionNode Write(PermissionId id) => new() { Permission = id, Kind = PermissionKind.Write };
}
