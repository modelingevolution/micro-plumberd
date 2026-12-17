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
    private RoleIdentifier _role;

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
        _role = role;
        var grants = _grants.Of(role);
        RoleName = _roles.GetById(role).Name;
        Groups = _tree.Tree.Groups.Select(g => GroupRow(g, [], grants)).ToList();
        Permissions = _tree.Tree.Permissions.Select(p => PermissionRow(p, [], grants)).ToList();
        Search(_filter);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    /// <summary>A permission's tick: grants or revokes it for the role shown.</summary>
    internal Task Tick(PermissionId permission, bool granted) => granted
        ? _bus.SendAsync(_role, new GrantPermission { Permission = permission })
        : _bus.SendAsync(_role, new RevokePermission { Permission = permission });

    /// <summary>A group's tick: grants or revokes the group for one kind for the role shown.</summary>
    internal Task Tick(PermissionGroupId group, PermissionKind kind, bool granted) => granted
        ? _bus.SendAsync(_role, new GrantGroup { Group = group, Kind = kind })
        : _bus.SendAsync(_role, new RevokeGroup { Group = group, Kind = kind });

    private PermissionGroupRowVm GroupRow(PermissionGroupNode group, IReadOnlyList<PermissionGroupId> groupsAbove, RoleGrants grants)
    {
        IReadOnlyList<PermissionGroupId> path = [.. groupsAbove, group.Group];
        return new PermissionGroupRowVm(group.Group, _names.Of(group.Group), groupsAbove, grants, this,
            group.Groups.Select(g => GroupRow(g, path, grants)).ToList(),
            group.Permissions.Select(p => PermissionRow(p, path, grants)).ToList());
    }

    private PermissionRowVm PermissionRow(PermissionNode permission, IReadOnlyList<PermissionGroupId> groupsAbove, RoleGrants grants) =>
        new(permission, _names.Of(permission.Permission), groupsAbove, grants, this);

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
