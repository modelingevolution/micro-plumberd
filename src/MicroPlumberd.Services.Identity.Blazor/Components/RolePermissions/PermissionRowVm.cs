using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>A permission row: a read model has a Read tick, a command a Write tick.</summary>
public sealed class PermissionRowVm(PermissionView permission, PermissionNames names)
{
    /// <summary>The permission id (the type's full name).</summary>
    public PermissionId Permission => permission.Permission;

    /// <summary>The permission's name from the app's resources; its key when missing.</summary>
    public string Name => names.Of(permission.Permission);

    /// <summary>The depth of the row in the tree.</summary>
    public int Depth => permission.Depth;

    /// <summary>A read model: the row has a Read checkbox.</summary>
    public bool IsRead => permission.Kind == PermissionKind.Read;

    /// <summary>A command: the row has a Write checkbox.</summary>
    public bool IsWrite => permission.Kind == PermissionKind.Write;
}
