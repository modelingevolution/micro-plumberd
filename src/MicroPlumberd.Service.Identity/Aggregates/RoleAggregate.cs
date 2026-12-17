using System.Collections.Immutable;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Aggregates;

/// <summary>
/// Aggregate root managing role information in the identity system.
/// </summary>
[Aggregate]
[OutputStream("Role")]
public partial class RoleAggregate : AggregateBase<RoleIdentifier, RoleAggregate.RoleState>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RoleAggregate"/> class.
    /// </summary>
    /// <param name="id">The unique identifier for the role.</param>
    public RoleAggregate(RoleIdentifier id) : base(id) { }

    /// <summary>
    /// Represents the state of a role.
    /// </summary>
    public record RoleState
    {
        /// <summary>
        /// Gets the name of the role.
        /// </summary>
        public string Name { get; init; }

        /// <summary>
        /// Gets the normalized name of the role for case-insensitive comparisons.
        /// </summary>
        public string NormalizedName { get; init; }

        /// <summary>
        /// Gets a value indicating whether this role has been deleted.
        /// </summary>
        public bool IsDeleted { get; init; }

        /// <summary>The permissions granted one by one.</summary>
        public ImmutableHashSet<PermissionId> Permissions { get; init; } = [];

        /// <summary>The groups granted, per kind.</summary>
        public ImmutableHashSet<GroupGrant> Groups { get; init; } = [];
    }

    // Event application methods
    private static RoleState Given(RoleState state, RoleCreated ev)
    {
        return new RoleState
        {
            Name = ev.Name,
            NormalizedName = ev.NormalizedName,
            IsDeleted = false
        };
    }

    private static RoleState Given(RoleState state, RoleNameChanged ev)
    {
        return state with
        {
            Name = ev.Name,
            NormalizedName = ev.NormalizedName
        };
    }

    private static RoleState Given(RoleState state, RoleDeleted ev)
    {
        return state with { IsDeleted = true };
    }

    private static RoleState Given(RoleState state, PermissionGranted ev) =>
        state with { Permissions = state.Permissions.Add(ev.Permission) };

    private static RoleState Given(RoleState state, PermissionRevoked ev) =>
        state with { Permissions = state.Permissions.Remove(ev.Permission) };

    private static RoleState Given(RoleState state, GroupGranted ev) =>
        state with { Groups = state.Groups.Add(new GroupGrant(ev.Group, ev.Kind)) };

    private static RoleState Given(RoleState state, GroupRevoked ev) =>
        state with { Groups = state.Groups.Remove(new GroupGrant(ev.Group, ev.Kind)) };

    /// <summary>
    /// Creates a new role aggregate with the specified name.
    /// </summary>
    /// <param name="id">The unique identifier for the role.</param>
    /// <param name="name">The name of the role. Cannot be null or whitespace.</param>
    /// <param name="normalizedName">The normalized name of the role. Cannot be null or whitespace.</param>
    /// <returns>A new <see cref="RoleAggregate"/> instance.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> or <paramref name="normalizedName"/> is null or whitespace.</exception>
    public static RoleAggregate Create(RoleIdentifier id, string name, string normalizedName)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Role name cannot be empty", nameof(name));

        if (string.IsNullOrWhiteSpace(normalizedName))
            throw new ArgumentException("Normalized role name cannot be empty", nameof(normalizedName));

        var aggregate = Empty(id);
        aggregate.AppendPendingChange(new RoleCreated
        {
            Name = name,
            NormalizedName = normalizedName
        });

        return aggregate;
    }

    /// <summary>
    /// Changes the name of the role.
    /// </summary>
    /// <param name="name">The new name for the role. Cannot be null or whitespace.</param>
    /// <param name="normalizedName">The new normalized name for the role. Cannot be null or whitespace.</param>
    /// <exception cref="InvalidOperationException">Thrown when attempting to modify a deleted role.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> or <paramref name="normalizedName"/> is null or whitespace.</exception>
    public void ChangeName(string name, string normalizedName)
    {
        if (State.IsDeleted)
            throw new InvalidOperationException("Cannot modify a deleted role");

        // Only emit an event if the name has actually changed
        if (State.Name != name || State.NormalizedName != normalizedName)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Role name cannot be empty", nameof(name));

            if (string.IsNullOrWhiteSpace(normalizedName))
                throw new ArgumentException("Normalized role name cannot be empty", nameof(normalizedName));

            AppendPendingChange(new RoleNameChanged
            {
                Name = name,
                NormalizedName = normalizedName
            });
        }
    }

    /// <summary>
    /// Marks the role as deleted.
    /// </summary>
    public void Delete()
    {
        if (State.IsDeleted)
            return;

        AppendPendingChange(new RoleDeleted { });
    }

    /// <summary>Grants one permission.</summary>
    public void Grant(PermissionId permission) => AppendPendingChange(new PermissionGranted { Permission = permission });

    /// <summary>Grants every permission of <paramref name="kind"/> under <paramref name="group"/>, now and later.</summary>
    public void Grant(PermissionGroupId group, PermissionKind kind) =>
        AppendPendingChange(new GroupGranted { Group = group, Kind = kind });

    /// <summary>Grants the permission unless the role already holds it (the Administrator seed grant).</summary>
    public void EnsureGranted(PermissionId permission)
    {
        if (!State.Permissions.Contains(permission))
            Grant(permission);
    }

    /// <summary>Grants the group unless the role already holds that group grant (the Administrator seed grant).</summary>
    public void EnsureGranted(PermissionGroupId group, PermissionKind kind)
    {
        if (!State.Groups.Contains(new GroupGrant(group, kind)))
            Grant(group, kind);
    }

    /// <summary>
    /// Revokes every grant of <paramref name="kind"/> under <paramref name="group"/>: its own group grant, the
    /// group grants of the groups under it and the item grants under it. A granted group above it is replaced
    /// by grants of its other permissions of that kind, as for one item (no deny rules).
    /// </summary>
    public void Revoke(PermissionGroupId group, PermissionKind kind, PermissionTreeDefined tree)
    {
        var path = tree.GroupsDownTo(group);
        var removed = path[^1].PermissionsOf(kind).ToHashSet();
        ReplaceGrantedGroups(path.SkipLast(1), kind, removed);

        foreach (var under in GroupsUnder(path[^1]))
            AppendPendingChange(new GroupRevoked { Group = under, Kind = kind });
        foreach (var permission in removed)
            AppendPendingChange(new PermissionRevoked { Permission = permission });
    }

    /// <summary>
    /// Revokes one permission. A granted group that holds it is replaced by grants of the other permissions of
    /// the same kind under that group: there are no deny rules (README § "The roles list and the role-permissions page").
    /// </summary>
    public void Revoke(PermissionId permission, PermissionTreeDefined tree)
    {
        var groups = tree.GroupsAbove(permission);
        if (groups.Count > 0)
            ReplaceGrantedGroups(groups, groups[^1].Permissions.First(p => p.Permission == permission).Kind, [permission]);
        AppendPendingChange(new PermissionRevoked { Permission = permission });
    }

    /// <summary>Each of <paramref name="groups"/> granted for <paramref name="kind"/> becomes grants of its permissions of that kind except <paramref name="removed"/>.</summary>
    private void ReplaceGrantedGroups(IEnumerable<PermissionGroupNode> groups, PermissionKind kind, IReadOnlyCollection<PermissionId> removed)
    {
        foreach (var group in groups.Where(g => State.Groups.Contains(new GroupGrant(g.Group, kind))))
        {
            AppendPendingChange(new GroupRevoked { Group = group.Group, Kind = kind });
            foreach (var other in group.PermissionsOf(kind).Where(p => !removed.Contains(p)))
                Grant(other);
        }
    }

    private static IEnumerable<PermissionGroupId> GroupsUnder(PermissionGroupNode group) =>
        group.Groups.SelectMany(GroupsUnder).Prepend(group.Group);
}
