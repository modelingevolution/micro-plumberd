namespace MicroPlumberd.Services.Identity.Roles;

/// <summary>Puts the user in a role; the recipient is the user (epic 169: a tick on the users page).</summary>
public record AddUserToRole
{
    /// <summary>Exactly-once delivery.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The role the user joins.</summary>
    public required RoleIdentifier Role { get; init; }
}

/// <summary>Takes the user out of a role; the recipient is the user (epic 169: an untick on the users page).</summary>
public record RemoveUserFromRole
{
    /// <summary>Exactly-once delivery.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The role the user leaves.</summary>
    public required RoleIdentifier Role { get; init; }
}
