using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Aggregates;

/// <summary>An item tick removed: undoes an item grant.</summary>
[OutputStream("Role")]
public record PermissionRevoked
{
    /// <summary>The permission revoked.</summary>
    public required PermissionId Permission { get; init; }
}
