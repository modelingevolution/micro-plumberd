using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.ReadModels;
using MicroPlumberd.Services.Identity.Roles;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Users;

/// <summary>
/// One user's membership of one role: ticked when the user is in the role (<see cref="Membership"/>, from the read
/// model); a tick sends the add or the remove, each a UI command (disabled in flight and when the signed-in user may
/// not send it). The view observes <see cref="Membership"/> and the command it shows.
/// </summary>
public sealed class UserRoleCellVm
{
    private readonly RoleIdentifier _role;

    /// <summary>Creates the cell of <paramref name="role"/>, labelled <paramref name="label"/>, over the user's <paramref name="membership"/>.</summary>
    public UserRoleCellVm(RoleIdentifier role, string label, UserRoles membership, IUiCommandInvoker commands)
    {
        _role = role;
        Label = label;
        Membership = membership;
        Add = commands.Create<AddUserToRole, object>();
        Remove = commands.Create<RemoveUserFromRole, object>();
    }

    /// <summary>What a screen reader says: the role and the user ("Accountant for clerk"), as the mockup labels the box.</summary>
    public string Label { get; }

    /// <summary>The roles the user is in; raises a change when the user joins or leaves a role.</summary>
    public UserRoles Membership { get; }

    /// <summary>The user is in the role.</summary>
    public bool IsMember => Membership.Contains(_role);

    /// <summary>Puts the user in the role. Its handler declares no fault.</summary>
    public UiCommand<AddUserToRole, object> Add { get; }

    /// <summary>Takes the user out of the role. Its handler declares no fault.</summary>
    public UiCommand<RemoveUserFromRole, object> Remove { get; }

    /// <summary>What the tick sends now: the remove when the box shows ticked, otherwise the add.</summary>
    public UiCommandBase Tick => IsMember ? Remove : Add;

    /// <summary>The tick pressed: decided from what the box shows.</summary>
    public Task Press() => IsMember
        ? Remove.ExecuteAsync(new RemoveUserFromRole { Role = _role })
        : Add.ExecuteAsync(new AddUserToRole { Role = _role });
}
