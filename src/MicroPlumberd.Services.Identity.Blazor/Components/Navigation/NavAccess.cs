using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Navigation;

/// <summary>
/// The longest entry path that holds the address decides (<c>/products/families</c> over <c>/products</c>); the stored
/// tree gives the permissions under its group, the scope's user which it holds.
/// </summary>
internal sealed class NavAccess(IEnumerable<NavEntry> entries, PermissionTreeModel tree, IPermissionContext permissions) : INavAccess
{
    public Access For(string address) =>
        entries.Where(e => e.Holds(address)).MaxBy(e => e.Trimmed.Length) is { } entry
            ? new(tree.Tree.PermissionsOf(entry.Group, PermissionKind.Read)
                .Concat(tree.Tree.PermissionsOf(entry.Group, PermissionKind.Write))
                .Any(p => permissions.For(p).IsGranted))
            : new(true);
}
