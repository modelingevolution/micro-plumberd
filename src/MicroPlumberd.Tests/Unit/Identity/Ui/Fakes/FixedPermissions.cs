using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Tests.Unit.Identity.Ui.Fakes;

/// <summary>A user who holds every permission, or none.</summary>
public sealed class FixedPermissions(bool granted) : IPermissionContext
{
    public static readonly FixedPermissions All = new(true);
    public static readonly FixedPermissions None = new(false);

    public Access For(PermissionId permission) => new(granted);
}
