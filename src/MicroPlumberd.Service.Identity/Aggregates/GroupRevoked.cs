using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Aggregates;

/// <summary>A group tick removed: undoes a group grant.</summary>
[OutputStream("Role")]
public record GroupRevoked
{
    /// <summary>The group revoked.</summary>
    public required PermissionGroupId Group { get; init; }

    /// <summary>Read: the read models under the group; Write: the commands.</summary>
    public required PermissionKind Kind { get; init; }
}
