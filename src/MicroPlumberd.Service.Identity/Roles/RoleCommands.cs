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

/// <summary>
/// Why a role change was refused: the codes of ASP.NET Core Identity's errors (<c>DuplicateRoleName</c>, ...) or
/// <c>RoleNotFound</c>, and the role's name as their parameter. The words come from resources at the door.
/// </summary>
public record RoleRefused(IReadOnlyList<string> Codes, string Role);
