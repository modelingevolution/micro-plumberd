using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.ComponentModel;
using MicroPlumberd.Services.Identity.Aggregates;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>The grants of every role, for the role-permissions page.</summary>
[EventHandler]
public partial class RoleGrantsModel
{
    private readonly ConcurrentDictionary<RoleIdentifier, RoleGrants> _grantsByRole = new();

    /// <summary>The grants of <paramref name="role"/>; empty until its first grant.</summary>
    /// <remarks>
    /// A read inserts the empty grants, so a page opened before the role's first grant holds the same object the
    /// next grant event fills, and its rows see that change.
    /// </remarks>
    public RoleGrants Of(RoleIdentifier role) => _grantsByRole.GetOrAdd(role, _ => new RoleGrants());

    private Task Given(Metadata m, PermissionGranted ev)
    {
        var grants = Of(m.StreamId<RoleIdentifier>());
        grants.Set(grants.Permissions.Add(ev.Permission), grants.Groups);
        return Task.CompletedTask;
    }

    private Task Given(Metadata m, PermissionRevoked ev)
    {
        var grants = Of(m.StreamId<RoleIdentifier>());
        grants.Set(grants.Permissions.Remove(ev.Permission), grants.Groups);
        return Task.CompletedTask;
    }

    private Task Given(Metadata m, GroupGranted ev)
    {
        var grants = Of(m.StreamId<RoleIdentifier>());
        grants.Set(grants.Permissions, grants.Groups.Add(new GroupGrant(ev.Group, ev.Kind)));
        return Task.CompletedTask;
    }

    private Task Given(Metadata m, GroupRevoked ev)
    {
        var grants = Of(m.StreamId<RoleIdentifier>());
        grants.Set(grants.Permissions, grants.Groups.Remove(new GroupGrant(ev.Group, ev.Kind)));
        return Task.CompletedTask;
    }
}

/// <summary>The grants of one role; raises <see cref="PropertyChanged"/> after every change.</summary>
public sealed class RoleGrants : INotifyPropertyChanged
{
    /// <summary>The permissions granted one by one.</summary>
    public ImmutableHashSet<PermissionId> Permissions { get; private set; } = [];

    /// <summary>The groups granted, per kind.</summary>
    public ImmutableHashSet<GroupGrant> Groups { get; private set; } = [];

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    internal void Set(ImmutableHashSet<PermissionId> permissions, ImmutableHashSet<GroupGrant> groups)
    {
        Permissions = permissions;
        Groups = groups;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
