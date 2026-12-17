using Microsoft.AspNetCore.Identity;

namespace MicroPlumberd.Services.Identity.Roles;

/// <summary>Adds, renames and deletes roles through <see cref="RoleManager{TRole}"/>, which validates and stores them as before.</summary>
[CommandHandler]
public partial class RolesCommandHandler(RoleManager<Role> roles)
{
    /// <summary>Adds the role under the sender's id.</summary>
    [ThrowsFaultException<RoleRefused>]
    public async Task Handle(RoleIdentifier id, CreateRole cmd) =>
        Accepted(await roles.CreateAsync(new Role { Id = id.ToString(), Name = cmd.Name }));

    /// <summary>Renames the role; the read model's role is not touched until the rename is stored.</summary>
    [ThrowsFaultException<RoleRefused>]
    public async Task Handle(RoleIdentifier id, RenameRole cmd)
    {
        var current = await Find(id);
        Accepted(await roles.UpdateAsync(new Role { Id = current.Id, Name = cmd.Name, ConcurrencyStamp = current.ConcurrencyStamp }));
    }

    /// <summary>Deletes the role.</summary>
    [ThrowsFaultException<RoleRefused>]
    public async Task Handle(RoleIdentifier id, DeleteRole cmd) => Accepted(await roles.DeleteAsync(await Find(id)));

    private async Task<Role> Find(RoleIdentifier id) =>
        await roles.FindByIdAsync(id.ToString()) ?? throw new FaultException<RoleRefused>(new RoleRefused("Role not found"), 404);

    private static void Accepted(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new FaultException<RoleRefused>(new RoleRefused(string.Join(", ", result.Errors.Select(e => e.Description))), 409);
    }
}
