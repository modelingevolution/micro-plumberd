namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>Ticks an item for the role.</summary>
public record GrantPermission
{
    /// <summary>Exactly-once delivery.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The permission.</summary>
    public required PermissionId Permission { get; init; }
}
