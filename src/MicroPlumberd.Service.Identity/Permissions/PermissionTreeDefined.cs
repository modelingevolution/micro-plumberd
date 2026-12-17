using System.Text.Json;
using System.Text.Json.Serialization;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Read: a read model, shown with a Read tick. Write: a command, shown with a Write tick.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<PermissionKind>))]
public enum PermissionKind
{
    /// <summary>A read model.</summary>
    Read,
    /// <summary>A command.</summary>
    Write
}

/// <summary>
/// The app's whole permission tree, appended at startup to the stream <c>PermissionTree-{app assembly name}</c>
/// when it differs from the last one there, or there is none.
/// </summary>
[OutputStream(PermissionTreeStream.Category)]
public sealed record PermissionTreeDefined
{
    /// <summary>The top groups, in the order of <c>permissions.yaml</c>.</summary>
    public required IReadOnlyList<PermissionGroupNode> Groups { get; init; }

    /// <summary>The permissions <c>permissions.yaml</c> does not place: they sit at the root.</summary>
    public required IReadOnlyList<PermissionNode> Permissions { get; init; }

    /// <summary>True when both trees have the same groups, order and permissions.</summary>
    public bool IsSameTreeAs(PermissionTreeDefined other) =>
        JsonSerializer.Serialize(this) == JsonSerializer.Serialize(other);

    /// <summary>The groups that hold <paramref name="permission"/>, outermost first; empty when it sits at the root.</summary>
    public IReadOnlyList<PermissionGroupNode> GroupsAbove(PermissionId permission)
    {
        foreach (var group in Groups)
            if (group.PathTo(permission) is { } path)
                return path;
        return [];
    }

    /// <summary>The groups from the top down to <paramref name="group"/>, which is last; empty when it is not in the tree.</summary>
    public IReadOnlyList<PermissionGroupNode> GroupsDownTo(PermissionGroupId group)
    {
        foreach (var top in Groups)
            if (top.PathTo(group) is { } path)
                return path;
        return [];
    }

    /// <summary>The permissions of <paramref name="kind"/> under <paramref name="group"/>, at any depth; none when the group is not in the tree.</summary>
    public IEnumerable<PermissionId> PermissionsOf(PermissionGroupId group, PermissionKind kind) =>
        Groups.Select(g => g.Find(group)).FirstOrDefault(g => g != null)?.PermissionsOf(kind) ?? [];
}

/// <summary>A group of the permission tree with its sub-groups and permissions, in file order.</summary>
public sealed record PermissionGroupNode
{
    /// <summary>The group id from <c>permissions.yaml</c>.</summary>
    public required PermissionGroupId Group { get; init; }

    /// <summary>The sub-groups.</summary>
    public required IReadOnlyList<PermissionGroupNode> Groups { get; init; }

    /// <summary>The permissions placed in this group.</summary>
    public required IReadOnlyList<PermissionNode> Permissions { get; init; }

    /// <summary>Every permission of <paramref name="kind"/> in this group and its sub-groups.</summary>
    public IEnumerable<PermissionId> PermissionsOf(PermissionKind kind) =>
        Permissions.Where(p => p.Kind == kind).Select(p => p.Permission)
            .Concat(Groups.SelectMany(g => g.PermissionsOf(kind)));

    /// <summary>This group or the sub-group <paramref name="group"/> at any depth; null when neither is.</summary>
    internal PermissionGroupNode? Find(PermissionGroupId group) =>
        Group == group ? this : Groups.Select(g => g.Find(group)).FirstOrDefault(g => g != null);

    /// <summary>This group and the sub-groups down to <paramref name="group"/>; null when it is not under this one.</summary>
    internal IReadOnlyList<PermissionGroupNode>? PathTo(PermissionGroupId group)
    {
        if (Group == group)
            return [this];
        foreach (var sub in Groups)
            if (sub.PathTo(group) is { } path)
                return [this, .. path];
        return null;
    }

    /// <summary>This group and the sub-groups down to the one that holds <paramref name="permission"/>; null when none does.</summary>
    internal IReadOnlyList<PermissionGroupNode>? PathTo(PermissionId permission)
    {
        if (Permissions.Any(p => p.Permission == permission))
            return [this];
        foreach (var group in Groups)
            if (group.PathTo(permission) is { } path)
                return [this, .. path];
        return null;
    }
}

/// <summary>A permission of the tree.</summary>
public sealed record PermissionNode
{
    /// <summary>The full type name of the command or read model.</summary>
    public required PermissionId Permission { get; init; }

    /// <summary>Read for a read model, Write for a command.</summary>
    public required PermissionKind Kind { get; init; }
}
