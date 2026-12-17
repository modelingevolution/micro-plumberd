using Microsoft.AspNetCore.Identity;

namespace MicroPlumberd.Services.Identity.Roles;

/// <summary>Adds, renames and deletes roles through <see cref="RoleManager{TRole}"/>, which validates and stores them as before.</summary>
[CommandHandler]
public partial class RolesCommandHandler(RoleManager<Role> roles)
{
    /// <summary>Adds the role under the sender's id.</summary>
    [ThrowsFaultException<RoleRefused>]
    public async Task Handle(RoleIdentifier id, CreateRole cmd) =>
        Accepted(await roles.CreateAsync(new Role { Id = id.ToString(), Name = cmd.Name }), cmd.Name);

    /// <summary>Renames the role; the read model's role is not touched until the rename is stored.</summary>
    [ThrowsFaultException<RoleRefused>]
    public async Task Handle(RoleIdentifier id, RenameRole cmd)
    {
        var current = await Find(id);
        Accepted(await roles.UpdateAsync(new Role { Id = current.Id, Name = cmd.Name, ConcurrencyStamp = current.ConcurrencyStamp }), cmd.Name);
    }

    /// <summary>Deletes the role.</summary>
    [ThrowsFaultException<RoleRefused>]
    public async Task Handle(RoleIdentifier id, DeleteRole cmd)
    {
        var current = await Find(id);
        Accepted(await roles.DeleteAsync(current), current.Name ?? string.Empty);
    }

    private async Task<Role> Find(RoleIdentifier id) =>
        await roles.FindByIdAsync(id.ToString()) ?? throw new FaultException<RoleRefused>(new RoleRefused(["RoleNotFound"], id.ToString()), 404);

    /// <summary>An error Identity gives without a code (the store's own failures) is reported as <c>IdentityError</c>.</summary>
    private static void Accepted(IdentityResult result, string role)
    {
        if (!result.Succeeded)
            throw new FaultException<RoleRefused>(new RoleRefused(result.Errors.Select(e => e.Code ?? nameof(IdentityError)).ToList(), role), 409);
    }
}
