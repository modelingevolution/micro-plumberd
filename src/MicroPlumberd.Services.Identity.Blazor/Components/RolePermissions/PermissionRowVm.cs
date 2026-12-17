using System.ComponentModel;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>
/// A permission row: a read model has a Read tick, a command a Write tick. Ticked when the role has the permission
/// or a group above it of the same kind; a tick sends one grant or revoke.
/// </summary>
public sealed class PermissionRowVm : INotifyPropertyChanged, IDisposable
{
    private readonly PermissionNode _permission;
    private readonly IReadOnlyList<PermissionGroupId> _groupsAbove;
    private readonly RoleIdentifier _role;
    private readonly RoleGrants _grants;
    private readonly ICommandBus _bus;

    /// <summary>Creates the row of <paramref name="permission"/> under <paramref name="groupsAbove"/> (outermost first).</summary>
    public PermissionRowVm(PermissionNode permission, IReadOnlyList<PermissionGroupId> groupsAbove, RoleIdentifier role,
        RoleGrants grants, ICommandBus bus, PermissionNames names)
    {
        _permission = permission;
        _groupsAbove = groupsAbove;
        _role = role;
        _grants = grants;
        _bus = bus;
        Name = names.Of(permission.Permission);
        _grants.PropertyChanged += OnGrantsChanged;
    }

    /// <summary>The permission id (the type's full name).</summary>
    public PermissionId Permission => _permission.Permission;

    /// <summary>Read for a read model, Write for a command.</summary>
    public PermissionKind Kind => _permission.Kind;

    /// <summary>The permission's name from the app's resources; its key when missing.</summary>
    public string Name { get; }

    /// <summary>The depth of the row in the tree.</summary>
    public int Depth => _groupsAbove.Count;

    /// <summary>A read model: the row has a Read checkbox.</summary>
    public bool IsRead => Kind == PermissionKind.Read;

    /// <summary>A command: the row has a Write checkbox.</summary>
    public bool IsWrite => Kind == PermissionKind.Write;

    /// <summary>The role has the permission, itself or through a group above it.</summary>
    public bool IsGranted =>
        _grants.Permissions.Contains(Permission) || _groupsAbove.Any(g => _grants.Groups.Contains(new GroupGrant(g, Kind)));

    /// <summary>The row matches the search (all rows when there is none).</summary>
    public bool IsVisible { get; private set; } = true;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Ticked: grants the permission; unticked: revokes it.</summary>
    public Task Tick(bool granted) => granted
        ? _bus.SendAsync(_role, new GrantPermission { Permission = Permission })
        : _bus.SendAsync(_role, new RevokePermission { Permission = Permission });

    internal bool ApplyFilter(string text)
    {
        IsVisible = text.Length == 0 || Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
        return IsVisible;
    }

    private void OnGrantsChanged(object? sender, PropertyChangedEventArgs e) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsGranted)));

    /// <inheritdoc/>
    public void Dispose() => _grants.PropertyChanged -= OnGrantsChanged;
}
