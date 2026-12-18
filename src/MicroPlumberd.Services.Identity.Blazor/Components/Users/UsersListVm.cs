using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;
using ModelingEvolution.Observable;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Users;

/// <summary>
/// The users page of one circuit: a row per user of <see cref="UsersModel"/> and a column per role of
/// <see cref="RolesModel"/>; each cell ticks the user's membership of the role (epic 169 mockup <c>users</c>).
/// Rows and columns follow users and roles being added and deleted; each tick follows the user's roles. A user's name
/// and e-mail and a role's label on a row are read when the row is made.
/// The page observes the singleton read models only through its own two views, which <see cref="Dispose"/> releases.
/// </summary>
public sealed class UsersListVm : IDisposable
{
    private readonly UserAuthorizationModel _authorization;
    private readonly ICommandBus _bus;
    private readonly IPermissionContext _permissions;

    /// <summary>Creates the page over the singleton read models, the circuit's command bus and the user's permissions.</summary>
    public UsersListVm(UsersModel users, RolesModel roles, UserAuthorizationModel authorization, ICommandBus bus,
        IPermissionContext permissions)
    {
        _authorization = authorization;
        _bus = bus;
        _permissions = permissions;
        Roles = new ObservableCollectionView<Role>(roles.Items);
        Rows = new ObservableCollectionView<UserRowVm, User>(Row, users.Items);
    }

    /// <summary>One row per user, in the read model's order.</summary>
    public ObservableCollectionView<UserRowVm, User> Rows { get; }

    /// <summary>One column per role, in the read model's order.</summary>
    public ObservableCollectionView<Role> Roles { get; }

    /// <summary>Releases the two views from the singleton read models.</summary>
    public void Dispose()
    {
        Rows.Dispose();
        Roles.Dispose();
    }

    private UserRowVm Row(User user)
    {
        var id = UserIdentifier.Parse(user.Id);
        return new UserRowVm(user, _authorization.RolesOf(id), new UserCommands(id, _bus, _permissions));
    }
}

/// <summary>One user: its name, its e-mail and a cell per role.</summary>
public sealed class UserRowVm(User source, UserRoles membership, IUiCommandInvoker commands) : IViewFor<User>, IEquatable<UserRowVm>
{
    private readonly Dictionary<Role, UserRoleCellVm> _cellsByRole = new(ReferenceEqualityComparer.Instance);

    /// <inheritdoc/>
    public User Source { get; } = source;

    /// <summary>The user's name.</summary>
    public string? UserName => Source.UserName;

    /// <summary>The user's e-mail.</summary>
    public string? Email => Source.Email;

    /// <summary>The cell of <paramref name="role"/> in this row, made once per role item (a renamed role is a new item, so a new label).</summary>
    public UserRoleCellVm Cell(Role role)
    {
        if (!_cellsByRole.TryGetValue(role, out var cell))
            _cellsByRole[role] = cell = new UserRoleCellVm(RoleIdentifier.Parse(role.Id), $"{role.Name} for {UserName}", membership, commands);
        return cell;
    }

    /// <inheritdoc/>
    public bool Equals(UserRowVm? other) => ReferenceEquals(Source, other?.Source);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as UserRowVm);

    /// <inheritdoc/>
    public override int GetHashCode() => Source.GetHashCode();
}

/// <summary>Sends a cell's command to the user of its row, on the circuit's bus.</summary>
internal sealed class UserCommands(UserIdentifier user, ICommandBus bus, IPermissionContext permissions) : IUiCommandInvoker
{
    public IPermissionContext Permissions => permissions;

    public async Task<bool> SendAsync<TCommand>(TCommand command) where TCommand : notnull
    {
        await bus.SendAsync(user, command);
        return true;
    }
}
