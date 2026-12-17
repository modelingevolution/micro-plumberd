namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>Unticks a group for the role, for one kind.</summary>
public record RevokeGroup
{
    /// <summary>Exactly-once delivery.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The group.</summary>
    public required PermissionGroupId Group { get; init; }

    /// <summary>Read or Write.</summary>
    public required PermissionKind Kind { get; init; }
}
