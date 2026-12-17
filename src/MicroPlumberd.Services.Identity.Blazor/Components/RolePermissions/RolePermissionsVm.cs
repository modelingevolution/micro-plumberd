using System.ComponentModel;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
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
    private readonly IPermissionContext _permissions;
    private string _filter = string.Empty;

    /// <summary>Creates the page's view-model over the singleton read models, the circuit's command bus and the user's permissions.</summary>
    public RolePermissionsVm(PermissionTreeModel tree, RolesModel roles, RoleGrantsModel grants, PermissionNames names, ICommandBus bus,
        IPermissionContext permissions)
    {
        _tree = tree;
        _roles = roles;
        _grants = grants;
        _names = names;
        _bus = bus;
        _permissions = permissions;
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

    /// <summary>Shows the permissions of <paramref name="role"/>, with the ticks the user may press read now (a role change shows on the next open).</summary>
    public void Open(RoleIdentifier role)
    {
        Dispose();
        var grants = _grants.Of(role);
        var commands = new RecipientCommandInvoker(_bus, _permissions, role);
        RoleName = _roles.GetById(role).Name;
        Groups = _tree.Tree.Groups.Select(g => GroupRow(g, [], grants, commands)).ToList();
        Permissions = _tree.Tree.Permissions.Select(p => PermissionRow(p, [], grants, commands)).ToList();
        Search(_filter);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    private PermissionGroupRowVm GroupRow(PermissionGroupNode group, IReadOnlyList<PermissionGroupId> groupsAbove, RoleGrants grants,
        IUiCommandInvoker commands)
    {
        IReadOnlyList<PermissionGroupId> path = [.. groupsAbove, group.Group];
        return new PermissionGroupRowVm(group.Group, _names.Of(group.Group), groupsAbove, grants, commands,
            group.Groups.Select(g => GroupRow(g, path, grants, commands)).ToList(),
            group.Permissions.Select(p => PermissionRow(p, path, grants, commands)).ToList());
    }

    private PermissionRowVm PermissionRow(PermissionNode permission, IReadOnlyList<PermissionGroupId> groupsAbove, RoleGrants grants,
        IUiCommandInvoker commands) =>
        new(permission, _names.Of(permission.Permission), groupsAbove, grants, commands);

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
