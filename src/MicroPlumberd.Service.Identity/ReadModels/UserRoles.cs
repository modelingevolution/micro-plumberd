using System.Collections.Immutable;
using System.ComponentModel;

namespace MicroPlumberd.Services.Identity.ReadModels;

/// <summary>The roles one user is in; raises <see cref="PropertyChanged"/> after every change (the users page's ticks follow it).</summary>
public sealed class UserRoles : INotifyPropertyChanged
{
    /// <summary>The roles the user is in.</summary>
    public ImmutableHashSet<RoleIdentifier> Roles { get; private set; } = [];

    /// <summary>Is the user in <paramref name="role"/>.</summary>
    public bool Contains(RoleIdentifier role) => Roles.Contains(role);

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    internal void Set(ImmutableHashSet<RoleIdentifier> roles)
    {
        if (ReferenceEquals(Roles, roles)) return;
        Roles = roles;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Roles)));
    }
}
