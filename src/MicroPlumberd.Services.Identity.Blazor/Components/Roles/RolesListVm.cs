using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;
using ModelingEvolution.Observable;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>
/// The roles list of one circuit: a row per role of <see cref="RolesModel"/>, following it, and the Add, Edit and Delete
/// dialogs. Nothing on it changes while it is shown; the rows and the dialogs raise their own changes.
/// </summary>
public sealed class RolesListVm : IDisposable
{
    private readonly ObservableCollectionView<RoleRowVm, Role> _rows;

    /// <summary>Creates the list over the singleton roles read model, the circuit's bus and the user's permissions.</summary>
    public RolesListVm(RolesModel roles, ICommandBus bus, IPermissionContext permissions)
    {
        Add = new AddRoleVm(bus, permissions);
        Rename = new RenameRoleVm(bus, permissions);
        Delete = new DeleteRoleVm(bus, permissions);
        _rows = new ObservableCollectionView<RoleRowVm, Role>(Row, roles.Items);
    }

    /// <summary>One row per role, in the read model's order.</summary>
    public ObservableCollectionView<RoleRowVm, Role> Rows => _rows;

    /// <summary>The Add Role dialog.</summary>
    public AddRoleVm Add { get; }

    /// <summary>The Edit Role dialog.</summary>
    public RenameRoleVm Rename { get; }

    /// <summary>The Delete Role dialog.</summary>
    public DeleteRoleVm Delete { get; }

    /// <inheritdoc/>
    public void Dispose() => _rows.Dispose();

    private RoleRowVm Row(Role role) => new(role, this);
}

/// <summary>One role in the list; its Edit and Delete keys open the list's dialogs for it.</summary>
public sealed class RoleRowVm(Role source, RolesListVm list) : IViewFor<Role>, IEquatable<RoleRowVm>
{
    /// <inheritdoc/>
    public Role Source { get; } = source;

    /// <summary>The role's name.</summary>
    public string? Name => Source.Name;

    /// <summary>The role's permissions page.</summary>
    public string PermissionsHref => $"roles/{Source.Id}/permissions";

    /// <summary>Opens the Edit Role dialog for this role.</summary>
    public void Rename() => list.Rename.Open(Source);

    /// <summary>Opens the Delete Role dialog for this role.</summary>
    public void Delete() => list.Delete.Open(Source);

    /// <inheritdoc/>
    public bool Equals(RoleRowVm? other) => ReferenceEquals(Source, other?.Source);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as RoleRowVm);

    /// <inheritdoc/>
    public override int GetHashCode() => Source.GetHashCode();
}
