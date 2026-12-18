using MicroPlumberd.Services.Identity.Aggregates;

namespace MicroPlumberd.Services.Identity.Roles;

/// <summary>Stores a user's role membership: the same aggregate calls <see cref="UserStore"/> makes for ASP.NET Identity.</summary>
[CommandHandler]
public partial class UserRolesCommandHandler(IPlumber plumber)
{
    /// <summary>Appends <c>RoleAdded</c> to the user, unless the user already holds the role.</summary>
    public async Task Handle(UserIdentifier id, AddUserToRole cmd)
    {
        var user = await plumber.Get<AuthorizationUserAggregate>(id);
        user.AddRole(cmd.Role);
        await plumber.SaveChanges(user);
    }

    /// <summary>Appends <c>RoleRemoved</c> to the user, unless the user does not hold the role.</summary>
    public async Task Handle(UserIdentifier id, RemoveUserFromRole cmd)
    {
        var user = await plumber.Get<AuthorizationUserAggregate>(id);
        user.RemoveRole(cmd.Role);
        await plumber.SaveChanges(user);
    }
}
