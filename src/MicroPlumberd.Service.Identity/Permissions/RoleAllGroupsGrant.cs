using MicroPlumberd.Services.Identity.Aggregates;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Grants a role every permission of the app (the seed's <c>GrantAllGroups</c>): each group of <c>permissions.yaml</c>,
/// Read and Write, and each permission the file places in no group.
/// </summary>
public sealed class RoleAllGroupsGrant(IPlumberInstance plumber, AppPermissionTree app)
{
    /// <summary>Grants <paramref name="role"/> each group and each root permission it does not hold yet.</summary>
    public async Task GrantAll(RoleIdentifier role)
    {
        var aggregate = await plumber.Get<RoleAggregate>(role);
        var tree = app.Build();
        foreach (var group in tree.Groups)
        {
            aggregate.EnsureGranted(group.Group, PermissionKind.Read);
            aggregate.EnsureGranted(group.Group, PermissionKind.Write);
        }
        foreach (var permission in tree.Permissions)
            aggregate.EnsureGranted(permission.Permission);

        if (aggregate.PendingEvents.Count > 0)
            await plumber.SaveChanges(aggregate);
    }
}
