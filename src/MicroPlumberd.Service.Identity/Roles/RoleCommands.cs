using System.ComponentModel.DataAnnotations;

namespace MicroPlumberd.Services.Identity.Roles;

/// <summary>Adds a role; the recipient is the new role's id, minted by the sender.</summary>
[ThrowsFaultException<RoleRefused>]
public record CreateRole
{
    /// <summary>Exactly-once delivery.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The role's name.</summary>
    [Required(ErrorMessage = "Role name is required")]
    public string Name { get; init; } = string.Empty;
}

/// <summary>Gives the role a new name.</summary>
[ThrowsFaultException<RoleRefused>]
public record RenameRole
{
    /// <summary>Exactly-once delivery.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The new name.</summary>
    [Required(ErrorMessage = "Role name is required")]
    public string Name { get; init; } = string.Empty;
}

/// <summary>Deletes the role.</summary>
[ThrowsFaultException<RoleRefused>]
public record DeleteRole
{
    /// <summary>Exactly-once delivery.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>Why ASP.NET Core Identity refused a role change, in its own words (a taken name, a role that is gone).</summary>
public record RoleRefused(string Reason);
