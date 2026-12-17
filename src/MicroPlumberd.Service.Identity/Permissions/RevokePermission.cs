namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>Unticks an item for the role; a granted group that holds it becomes item grants of the others.</summary>
public record RevokePermission
{
    /// <summary>Exactly-once delivery.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The permission.</summary>
    public required PermissionId Permission { get; init; }
}
