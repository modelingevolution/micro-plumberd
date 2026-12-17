using MicroPlumberd.Services.Identity.Aggregates;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>Grants a role every group of the app's <c>permissions.yaml</c>, Read and Write (the seed's <c>GrantAllGroups</c>).</summary>
public sealed class RoleAllGroupsGrant(IPlumberInstance plumber, PermissionTreeSource app)
{
    /// <summary>Grants <paramref name="role"/> each group it does not hold yet.</summary>
    public async Task GrantAll(RoleIdentifier role)
    {
        var aggregate = await plumber.Get<RoleAggregate>(role);
        using (var yaml = app.OpenPermissionsYaml())
            foreach (var group in PermissionTreeBuilder.Build([], [], yaml).Groups)
            {
                aggregate.EnsureGranted(group.Group, PermissionKind.Read);
                aggregate.EnsureGranted(group.Group, PermissionKind.Write);
            }

        if (aggregate.PendingEvents.Count > 0)
            await plumber.SaveChanges(aggregate);
    }
}
