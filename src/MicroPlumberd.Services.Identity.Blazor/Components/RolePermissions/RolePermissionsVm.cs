using System.ComponentModel;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>
/// The role-permissions page of one circuit: the role shown and the stored permission tree as rows.
/// </summary>
public sealed class RolePermissionsVm : INotifyPropertyChanged
{
    private readonly RolesModel _roles;

    /// <summary>Creates the page's view-model over the singleton read models.</summary>
    public RolePermissionsVm(PermissionTreeModel tree, RolesModel roles, PermissionNames names)
    {
        _roles = roles;
        Groups = tree.Tree.Groups.Select(g => new PermissionGroupRowVm(g, 0, names)).ToList();
        Permissions = tree.Tree.Permissions.Select(p => new PermissionRowVm(p, 0, names)).ToList();
    }

    /// <summary>The name of the role whose permissions are shown.</summary>
    public string RoleName { get; private set; } = string.Empty;

    /// <summary>The top groups, collapsed.</summary>
    public IReadOnlyList<PermissionGroupRowVm> Groups { get; }

    /// <summary>The permissions at the root of the tree.</summary>
    public IReadOnlyList<PermissionRowVm> Permissions { get; }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Shows the permissions of <paramref name="role"/>.</summary>
    public void Open(RoleIdentifier role)
    {
        RoleName = _roles.GetById(role).Name;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RoleName)));
    }
}
