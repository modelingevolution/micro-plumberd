using System.ComponentModel;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>
/// The role-permissions page of one circuit: the role shown and the stored permission tree as rows
/// (epic 169 README § "The roles list and the role-permissions page"). Follows <see cref="PermissionTreeModel"/>.
/// </summary>
public sealed class RolePermissionsVm : INotifyPropertyChanged, IDisposable
{
    private readonly PermissionTreeModel _tree;
    private readonly RolesModel _roles;
    private readonly PermissionNames _names;

    /// <summary>Creates the page's view-model over the singleton read models.</summary>
    public RolePermissionsVm(PermissionTreeModel tree, RolesModel roles, PermissionNames names)
    {
        _tree = tree;
        _roles = roles;
        _names = names;
        ShowTree();
        _tree.PropertyChanged += OnTreeChanged;
    }

    /// <summary>The name of the role whose permissions are shown.</summary>
    public string RoleName { get; private set; } = string.Empty;

    /// <summary>The top groups, collapsed.</summary>
    public IReadOnlyList<PermissionGroupRowVm> Groups { get; private set; } = [];

    /// <summary>The permissions at the root of the tree.</summary>
    public IReadOnlyList<PermissionRowVm> Permissions { get; private set; } = [];

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Shows the permissions of <paramref name="role"/>.</summary>
    public void Open(RoleIdentifier role)
    {
        RoleName = _roles.GetById(role)?.Name ?? string.Empty;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RoleName)));
    }

    private void OnTreeChanged(object? sender, PropertyChangedEventArgs e)
    {
        ShowTree();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Groups)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Permissions)));
    }

    private void ShowTree()
    {
        Groups = _tree.Tree.Groups.Select(g => new PermissionGroupRowVm(g, _names)).ToList();
        Permissions = _tree.Tree.Permissions.Select(p => new PermissionRowVm(p, _names)).ToList();
    }

    /// <inheritdoc/>
    public void Dispose() => _tree.PropertyChanged -= OnTreeChanged;
}
