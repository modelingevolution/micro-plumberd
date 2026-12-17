using System.ComponentModel;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>
/// The role-permissions page of one circuit: the role shown, the stored permission tree as rows that follow the
/// role's grants, and the search over the rows' names.
/// </summary>
public sealed class RolePermissionsVm : INotifyPropertyChanged, IDisposable
{
    private readonly PermissionTreeModel _tree;
    private readonly RolesModel _roles;
    private readonly RoleGrantsModel _grants;
    private readonly PermissionNames _names;
    private readonly ICommandBus _bus;
    private string _filter = string.Empty;

    /// <summary>Creates the page's view-model over the singleton read models and the circuit's command bus.</summary>
    public RolePermissionsVm(PermissionTreeModel tree, RolesModel roles, RoleGrantsModel grants, PermissionNames names, ICommandBus bus)
    {
        _tree = tree;
        _roles = roles;
        _grants = grants;
        _names = names;
        _bus = bus;
    }

    /// <summary>The name of the role whose permissions are shown.</summary>
    public string RoleName { get; private set; } = string.Empty;

    /// <summary>The top groups, collapsed.</summary>
    public IReadOnlyList<PermissionGroupRowVm> Groups { get; private set; } = [];

    /// <summary>The permissions at the root of the tree.</summary>
    public IReadOnlyList<PermissionRowVm> Permissions { get; private set; } = [];

    /// <summary>The search: only items whose name contains it are shown, with their groups.</summary>
    public string Filter => _filter;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Shows the permissions of <paramref name="role"/>.</summary>
    public void Open(RoleIdentifier role)
    {
        Dispose();
        var grants = _grants.Of(role);
        RoleName = _roles.GetById(role).Name;
        Groups = _tree.Tree.Groups.Select(g => new PermissionGroupRowVm(g, [], role, grants, _bus, _names)).ToList();
        Permissions = _tree.Tree.Permissions.Select(p => new PermissionRowVm(p, [], role, grants, _bus, _names)).ToList();
        Search(_filter);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    /// <summary>Filters the rows to the items whose name contains <paramref name="text"/>, with their groups.</summary>
    public void Search(string? text)
    {
        _filter = text ?? string.Empty;
        foreach (var group in Groups) group.ApplyFilter(_filter);
        foreach (var permission in Permissions) permission.ApplyFilter(_filter);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Filter)));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var group in Groups) group.Dispose();
        foreach (var permission in Permissions) permission.Dispose();
    }
}
