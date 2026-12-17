using System.ComponentModel;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;

/// <summary>
/// A group row: collapsed by default, expanded by its chevron. Its Read and Write checkboxes are checked when all
/// of that kind under it are granted, empty when none, indeterminate (null) when some; a tick sends the group's grant or
/// revoke for that kind, each a UI command (disabled in flight and when the user may not send it).
/// </summary>
public sealed class PermissionGroupRowVm : INotifyPropertyChanged, IDisposable
{
    private readonly IReadOnlyList<PermissionGroupId> _path;
    private readonly RoleGrants _grants;

    /// <summary>Creates the row of <paramref name="group"/>, named <paramref name="name"/>, under <paramref name="groupsAbove"/> with the rows under it.</summary>
    public PermissionGroupRowVm(PermissionGroupId group, string name, IReadOnlyList<PermissionGroupId> groupsAbove,
        RoleGrants grants, IUiCommandInvoker commands, IReadOnlyList<PermissionGroupRowVm> groups, IReadOnlyList<PermissionRowVm> permissions)
    {
        Group = group;
        Name = name;
        Depth = groupsAbove.Count;
        _path = [.. groupsAbove, group];
        _grants = grants;
        Grant = commands.Create<GrantGroup, object>();
        Revoke = commands.Create<RevokeGroup, object>();
        Groups = groups;
        Permissions = permissions;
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

    /// <summary>Grants the group for one kind. Its handler declares no fault.</summary>
    public UiCommand<GrantGroup, object> Grant { get; }

    /// <summary>Revokes everything of one kind under the group. Its handler declares no fault.</summary>
    public UiCommand<RevokeGroup, object> Revoke { get; }

    /// <summary>What the Read box sends now: the revoke when it shows checked, otherwise the grant.</summary>
    public UiCommandBase TickRead => CommandFor(PermissionKind.Read);

    /// <summary>What the Write box sends now: the revoke when it shows checked, otherwise the grant.</summary>
    public UiCommandBase TickWrite => CommandFor(PermissionKind.Write);

    /// <summary>The Read checkbox pressed: revokes Read under the group when it shows checked, otherwise grants the group for Read.</summary>
    public Task PressRead() => Press(PermissionKind.Read);

    /// <summary>The Write checkbox pressed: revokes Write under the group when it shows checked, otherwise grants the group for Write.</summary>
    public Task PressWrite() => Press(PermissionKind.Write);

    /// <summary>Checked (by this group, its items or a group above): the revoke; otherwise the grant.</summary>
    private UiCommandBase CommandFor(PermissionKind kind) => StateOf(kind) == true ? Revoke : Grant;

    /// <summary>Decided from what the box shows: checked revokes, otherwise grants.</summary>
    private Task Press(PermissionKind kind) => StateOf(kind) == true
        ? Revoke.ExecuteAsync(new RevokeGroup { Group = Group, Kind = kind })
        : Grant.ExecuteAsync(new GrantGroup { Group = Group, Kind = kind });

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
        Raise(nameof(TickRead));
        Raise(nameof(TickWrite));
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
