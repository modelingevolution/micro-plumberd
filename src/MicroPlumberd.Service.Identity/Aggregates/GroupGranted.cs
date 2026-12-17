using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Aggregates;

/// <summary>A group tick: every permission of the kind under the group, including ones added to it later.</summary>
[OutputStream("Role")]
public record GroupGranted
{
    /// <summary>The group granted.</summary>
    public required PermissionGroupId Group { get; init; }

    /// <summary>Read: the read models under the group; Write: the commands.</summary>
    public required PermissionKind Kind { get; init; }
}
