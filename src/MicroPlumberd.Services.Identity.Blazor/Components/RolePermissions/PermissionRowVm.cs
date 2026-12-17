using System.ComponentModel;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>
/// A permission row: a read model has a Read tick, a command a Write tick. Ticked when the role has the permission
/// or a group above it of the same kind; a tick sends the grant or the revoke, each a UI command (disabled in flight
/// and when the user may not send it).
/// </summary>
public sealed class PermissionRowVm : INotifyPropertyChanged, IDisposable
{
    private readonly PermissionNode _permission;
    private readonly IReadOnlyList<PermissionGroupId> _groupsAbove;
    private readonly RoleGrants _grants;

    /// <summary>Creates the row of <paramref name="permission"/>, named <paramref name="name"/>, under <paramref name="groupsAbove"/> (outermost first).</summary>
    public PermissionRowVm(PermissionNode permission, string name, IReadOnlyList<PermissionGroupId> groupsAbove,
        RoleGrants grants, IUiCommandInvoker commands)
    {
        _permission = permission;
        _groupsAbove = groupsAbove;
        _grants = grants;
        Name = name;
        Grant = commands.Create<GrantPermission, object>();
        Revoke = commands.Create<RevokePermission, object>();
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

    /// <summary>Grants the permission to the role. Its handler declares no fault.</summary>
    public UiCommand<GrantPermission, object> Grant { get; }

    /// <summary>Revokes the permission from the role. Its handler declares no fault.</summary>
    public UiCommand<RevokePermission, object> Revoke { get; }

    /// <summary>What the tick sends now: the revoke when the box shows ticked, otherwise the grant.</summary>
    public UiCommandBase Tick => IsGranted ? Revoke : Grant;

    /// <summary>The tick pressed: decided from what the box shows.</summary>
    public Task Press() => IsGranted
        ? Revoke.ExecuteAsync(new RevokePermission { Permission = Permission })
        : Grant.ExecuteAsync(new GrantPermission { Permission = Permission });

    internal bool ApplyFilter(string text)
    {
        IsVisible = text.Length == 0 || Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
        return IsVisible;
    }

    private void OnGrantsChanged(object? sender, PropertyChangedEventArgs e)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsGranted)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tick)));
    }

    /// <inheritdoc/>
    public void Dispose() => _grants.PropertyChanged -= OnGrantsChanged;
}
