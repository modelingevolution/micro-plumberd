using System.Collections.Concurrent;
using System.Collections.Immutable;
using MicroPlumberd.Services.Identity.Aggregates;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// The permissions each user holds through the roles: item grants, and group grants per kind over the app's stored
/// tree (a group grant covers every permission of that kind under the group, including ones a later tree adds).
/// Folded from the users' role memberships, the roles' grants and the tree; the only thing the checks ask
/// (epic 169 README § "Roles live in the event store").
/// </summary>
[EventHandler]
public partial class EffectivePermissionsModel(PermissionTreeSource app)
{
    private PermissionTreeDefined _tree = new() { Groups = [], Permissions = [] };
    private readonly Dictionary<RoleIdentifier, ImmutableHashSet<PermissionId>> _permissionsByRole = new();
    private readonly Dictionary<RoleIdentifier, ImmutableHashSet<GroupGrant>> _groupsByRole = new();
    private readonly Dictionary<UserIdentifier, ImmutableHashSet<RoleIdentifier>> _rolesByUser = new();
    private readonly ConcurrentDictionary<UserIdentifier, ImmutableHashSet<PermissionId>> _permissionsByUser = new();

    /// <summary>May <paramref name="user"/> use <paramref name="permission"/>.</summary>
    public Access For(UserIdentifier user, PermissionId permission) =>
        new(_permissionsByUser.TryGetValue(user, out var held) && held.Contains(permission));

    private Task Given(Metadata m, PermissionTreeDefined ev)
    {
        if (m.StreamId<string>() != app.Name) return Task.CompletedTask;
        _tree = ev;
        foreach (var user in _rolesByUser.Keys) Fold(user);
        return Task.CompletedTask;
    }

    private Task Given(Metadata m, PermissionGranted ev)
    {
        var role = m.StreamId<RoleIdentifier>();
        _permissionsByRole[role] = _permissionsByRole.GetValueOrDefault(role, []).Add(ev.Permission);
        return FoldUsersOf(role);
    }

    private Task Given(Metadata m, PermissionRevoked ev)
    {
        var role = m.StreamId<RoleIdentifier>();
        _permissionsByRole[role] = _permissionsByRole.GetValueOrDefault(role, []).Remove(ev.Permission);
        return FoldUsersOf(role);
    }

    private Task Given(Metadata m, GroupGranted ev)
    {
        var role = m.StreamId<RoleIdentifier>();
        _groupsByRole[role] = _groupsByRole.GetValueOrDefault(role, []).Add(new GroupGrant(ev.Group, ev.Kind));
        return FoldUsersOf(role);
    }

    private Task Given(Metadata m, GroupRevoked ev)
    {
        var role = m.StreamId<RoleIdentifier>();
        _groupsByRole[role] = _groupsByRole.GetValueOrDefault(role, []).Remove(new GroupGrant(ev.Group, ev.Kind));
        return FoldUsersOf(role);
    }

    private Task Given(Metadata m, RoleDeleted ev)
    {
        var role = m.StreamId<RoleIdentifier>();
        _permissionsByRole.Remove(role);
        _groupsByRole.Remove(role);
        return FoldUsersOf(role);
    }

    private Task Given(Metadata m, RoleAdded ev)
    {
        var user = m.StreamId<UserIdentifier>();
        _rolesByUser[user] = _rolesByUser.GetValueOrDefault(user, []).Add(ev.RoleId);
        Fold(user);
        return Task.CompletedTask;
    }

    private Task Given(Metadata m, RoleRemoved ev)
    {
        var user = m.StreamId<UserIdentifier>();
        _rolesByUser[user] = _rolesByUser.GetValueOrDefault(user, []).Remove(ev.RoleId);
        Fold(user);
        return Task.CompletedTask;
    }

    private Task FoldUsersOf(RoleIdentifier role)
    {
        foreach (var (user, roles) in _rolesByUser)
            if (roles.Contains(role)) Fold(user);
        return Task.CompletedTask;
    }

    private void Fold(UserIdentifier user) =>
        _permissionsByUser[user] = _rolesByUser[user]
            .SelectMany(role => _permissionsByRole.GetValueOrDefault(role, [])
                .Concat(_groupsByRole.GetValueOrDefault(role, []).SelectMany(g => _tree.PermissionsOf(g.Group, g.Kind))))
            .ToImmutableHashSet();
}
