using System.ComponentModel;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>A group row of the permission tree: collapsed by default, expanded by its chevron.</summary>
public sealed class PermissionGroupRowVm : INotifyPropertyChanged
{
    private readonly PermissionNames _names;

    /// <summary>Creates the row of <paramref name="group"/> at <paramref name="depth"/> with the rows under it.</summary>
    public PermissionGroupRowVm(PermissionGroupNode group, int depth, PermissionNames names)
    {
        _names = names;
        Group = group.Group;
        Depth = depth;
        Groups = group.Groups.Select(g => new PermissionGroupRowVm(g, depth + 1, names)).ToList();
        Permissions = group.Permissions.Select(p => new PermissionRowVm(p, depth + 1, names)).ToList();
        HasRead = Permissions.Any(p => p.IsRead) || Groups.Any(g => g.HasRead);
        HasWrite = Permissions.Any(p => p.IsWrite) || Groups.Any(g => g.HasWrite);
    }

    /// <summary>The group id.</summary>
    public PermissionGroupId Group { get; }

    /// <summary>The group's name from the app's resources; its key when missing.</summary>
    public string Name => _names.Of(Group);

    /// <summary>0 for a top group.</summary>
    public int Depth { get; }

    /// <summary>A read model is under the group: the row has a Read checkbox.</summary>
    public bool HasRead { get; }

    /// <summary>A command is under the group: the row has a Write checkbox.</summary>
    public bool HasWrite { get; }

    /// <summary>The sub-group rows.</summary>
    public IReadOnlyList<PermissionGroupRowVm> Groups { get; }

    /// <summary>The permission rows of the group.</summary>
    public IReadOnlyList<PermissionRowVm> Permissions { get; }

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
