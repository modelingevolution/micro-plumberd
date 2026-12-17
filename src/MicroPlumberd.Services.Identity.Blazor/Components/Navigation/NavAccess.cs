using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Navigation;

/// <summary>Asks the stored tree which permissions are under the entry's group, and the scope's user which it holds.</summary>
internal sealed class NavAccess(IEnumerable<NavEntry> entries, PermissionTreeModel tree, IPermissionContext permissions) : INavAccess
{
    public Access For(string address) =>
        entries.FirstOrDefault(e => e.Holds(address)) is { } entry
            ? new(tree.Tree.PermissionsOf(entry.Group, PermissionKind.Read)
                .Concat(tree.Tree.PermissionsOf(entry.Group, PermissionKind.Write))
                .Any(p => permissions.For(p).IsGranted))
            : new(true);
}
