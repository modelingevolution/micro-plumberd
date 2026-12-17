using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Aggregates;

/// <summary>An item tick: the role may use the permission.</summary>
[OutputStream("Role")]
public record PermissionGranted
{
    /// <summary>The permission granted.</summary>
    public required PermissionId Permission { get; init; }
}
