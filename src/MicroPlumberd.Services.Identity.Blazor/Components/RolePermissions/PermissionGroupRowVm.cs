using System.ComponentModel;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>A group row of the permission tree: collapsed by default, expanded by its chevron.</summary>
public sealed class PermissionGroupRowVm(PermissionGroupView group, PermissionNames names) : INotifyPropertyChanged
{
    /// <summary>The group id.</summary>
    public PermissionGroupId Group => group.Group;

    /// <summary>The group's name from the app's resources; its key when missing.</summary>
    public string Name => names.Of(group.Group);

    /// <summary>0 for a top group.</summary>
    public int Depth => group.Depth;

    /// <summary>A read model is under the group: the row has a Read checkbox.</summary>
    public bool HasRead => group.HasRead;

    /// <summary>A command is under the group: the row has a Write checkbox.</summary>
    public bool HasWrite => group.HasWrite;

    /// <summary>The sub-group rows.</summary>
    public IReadOnlyList<PermissionGroupRowVm> Groups { get; } = group.Groups.Select(g => new PermissionGroupRowVm(g, names)).ToList();

    /// <summary>The permission rows of the group.</summary>
    public IReadOnlyList<PermissionRowVm> Permissions { get; } = group.Permissions.Select(p => new PermissionRowVm(p, names)).ToList();

    /// <summary>The group's rows are shown.</summary>
    public bool IsExpanded { get; private set; }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Expands a collapsed group, collapses an expanded one.</summary>
    public void Toggle()
    {
        IsExpanded = !IsExpanded;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
    }
}
