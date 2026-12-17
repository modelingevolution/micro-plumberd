using System.ComponentModel;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>
/// A group row: collapsed by default, expanded by its chevron. Its Read and Write checkboxes are checked when all
/// of that kind under it are granted, empty when none, indeterminate (null) when some; a tick grants or revokes the group.
/// </summary>
public sealed class PermissionGroupRowVm : INotifyPropertyChanged, IDisposable
{
    private readonly IReadOnlyList<PermissionGroupId> _path;
    private readonly RoleIdentifier _role;
    private readonly RoleGrants _grants;
    private readonly ICommandBus _bus;

    /// <summary>Creates the row of <paramref name="group"/> under <paramref name="groupsAbove"/> with the rows under it.</summary>
    public PermissionGroupRowVm(PermissionGroupNode group, IReadOnlyList<PermissionGroupId> groupsAbove, RoleIdentifier role,
        RoleGrants grants, ICommandBus bus, PermissionNames names)
    {
        Group = group.Group;
        Depth = groupsAbove.Count;
        _path = [.. groupsAbove, group.Group];
        _role = role;
        _grants = grants;
        _bus = bus;
        Name = names.Of(Group);
        Groups = group.Groups.Select(g => new PermissionGroupRowVm(g, _path, role, grants, bus, names)).ToList();
        Permissions = group.Permissions.Select(p => new PermissionRowVm(p, _path, role, grants, bus, names)).ToList();
        HasRead = Permissions.Any(p => p.IsRead) || Groups.Any(g => g.HasRead);
        HasWrite = Permissions.Any(p => p.IsWrite) || Groups.Any(g => g.HasWrite);
        _grants.PropertyChanged += OnGrantsChanged;
    }

    /// <summary>The group id.</summary>
    public PermissionGroupId Group { get; }

    /// <summary>The group's name from the app's resources; its key when missing.</summary>
    public string Name { get; }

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

    /// <summary>All read models under the group granted: true; none: false; some: null.</summary>
    public bool? Read => StateOf(PermissionKind.Read);

    /// <summary>All commands under the group granted: true; none: false; some: null.</summary>
    public bool? Write => StateOf(PermissionKind.Write);

    /// <summary>The group's rows are shown.</summary>
    public bool IsExpanded { get; private set; }

    /// <summary>Something under the group matches the search (all groups when there is none).</summary>
    public bool IsVisible { get; private set; } = true;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Expands a collapsed group, collapses an expanded one.</summary>
    public void Toggle()
    {
        IsExpanded = !IsExpanded;
        Raise(nameof(IsExpanded));
    }

    /// <summary>The Read checkbox pressed: grants the group for Read, or revokes its Read grant.</summary>
    public Task TickRead(bool? _) => Tick(PermissionKind.Read);

    /// <summary>The Write checkbox pressed: grants the group for Write, or revokes its Write grant.</summary>
    public Task TickWrite(bool? _) => Tick(PermissionKind.Write);

    private Task Tick(PermissionKind kind) => _grants.Groups.Contains(new GroupGrant(Group, kind))
        ? _bus.SendAsync(_role, new RevokeGroup { Group = Group, Kind = kind })
        : _bus.SendAsync(_role, new GrantGroup { Group = Group, Kind = kind });

    private bool? StateOf(PermissionKind kind)
    {
        if (_path.Any(g => _grants.Groups.Contains(new GroupGrant(g, kind))))
            return true;
        var states = Permissions.Where(p => p.Kind == kind).Select(p => (bool?)p.IsGranted)
            .Concat(Groups.Where(g => kind == PermissionKind.Read ? g.HasRead : g.HasWrite).Select(g => g.StateOf(kind)))
            .ToList();
        if (states.All(s => s == true)) return true;
        if (states.All(s => s == false)) return false;
        return null;
    }

    internal bool ApplyFilter(string text)
    {
        var any = false;
        foreach (var group in Groups) any |= group.ApplyFilter(text);
        foreach (var permission in Permissions) any |= permission.ApplyFilter(text);
        IsVisible = text.Length == 0 || any;
        if (text.Length > 0) IsExpanded = any;
        Raise(nameof(IsVisible));
        Raise(nameof(IsExpanded));
        return IsVisible;
    }

    private void OnGrantsChanged(object? sender, PropertyChangedEventArgs e)
    {
        Raise(nameof(Read));
        Raise(nameof(Write));
    }

    private void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    /// <inheritdoc/>
    public void Dispose()
    {
        _grants.PropertyChanged -= OnGrantsChanged;
        foreach (var group in Groups) group.Dispose();
        foreach (var permission in Permissions) permission.Dispose();
    }
}
