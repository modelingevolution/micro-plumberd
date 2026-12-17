using MicroPlumberd.Services.Identity.Aggregates;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>Stores the grants a role gets on the role-permissions page: one tick, one command.</summary>
[CommandHandler]
public partial class RoleGrantsCommandHandler(IPlumber plumber, PermissionTreeModel tree)
{
    /// <summary>Grants one permission.</summary>
    public async Task Handle(RoleIdentifier id, GrantPermission cmd)
    {
        var role = await plumber.Get<RoleAggregate>(id);
        role.Grant(cmd.Permission);
        await plumber.SaveChanges(role);
    }

    /// <summary>Revokes one permission; a granted group holding it becomes grants of the others.</summary>
    public async Task Handle(RoleIdentifier id, RevokePermission cmd)
    {
        var role = await plumber.Get<RoleAggregate>(id);
        role.Revoke(cmd.Permission, tree.Tree);
        await plumber.SaveChanges(role);
    }

    /// <summary>Grants a group for one kind.</summary>
    public async Task Handle(RoleIdentifier id, GrantGroup cmd)
    {
        var role = await plumber.Get<RoleAggregate>(id);
        role.Grant(cmd.Group, cmd.Kind);
        await plumber.SaveChanges(role);
    }

    /// <summary>Revokes every grant of one kind under a group; a granted group above it becomes grants of the others.</summary>
    public async Task Handle(RoleIdentifier id, RevokeGroup cmd)
    {
        var role = await plumber.Get<RoleAggregate>(id);
        role.Revoke(cmd.Group, cmd.Kind, tree.Tree);
        await plumber.SaveChanges(role);
    }
}
