using System.ComponentModel;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// The app's stored permission tree: the last <see cref="PermissionTreeDefined"/> of the app's stream, folded into
/// the shape the role-permissions page shows (depths, and whether a group has read models / commands under it).
/// </summary>
[EventHandler]
public partial class PermissionTreeModel(PermissionTreeSource app) : INotifyPropertyChanged
{
    /// <summary>The stored tree; empty until the app's first tree is read.</summary>
    public PermissionTreeView Tree { get; private set; } = PermissionTreeView.Empty;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    private Task Given(Metadata m, PermissionTreeDefined ev)
    {
        if (m.StreamId<string>() != app.Name) return Task.CompletedTask;

        Tree = new PermissionTreeView(
            ev.Groups.Select(g => ToView(g, 0)).ToList(),
            ev.Permissions.Select(p => new PermissionView(p.Permission, p.Kind, 0)).ToList());
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tree)));
        return Task.CompletedTask;
    }

    private static PermissionGroupView ToView(PermissionGroupNode node, int depth)
    {
        var groups = node.Groups.Select(g => ToView(g, depth + 1)).ToList();
        var permissions = node.Permissions.Select(p => new PermissionView(p.Permission, p.Kind, depth + 1)).ToList();
        return new PermissionGroupView(node.Group, depth,
            HasRead: permissions.Any(p => p.Kind == PermissionKind.Read) || groups.Any(g => g.HasRead),
            HasWrite: permissions.Any(p => p.Kind == PermissionKind.Write) || groups.Any(g => g.HasWrite),
            groups, permissions);
    }
}

/// <summary>The permission tree as the role-permissions page shows it.</summary>
public sealed record PermissionTreeView(IReadOnlyList<PermissionGroupView> Groups, IReadOnlyList<PermissionView> Permissions)
{
    /// <summary>No tree stored yet.</summary>
    public static PermissionTreeView Empty { get; } = new([], []);
}

/// <summary>A group row: its depth, and whether any read model (Read) or command (Write) is under it.</summary>
public sealed record PermissionGroupView(PermissionGroupId Group, int Depth, bool HasRead, bool HasWrite,
    IReadOnlyList<PermissionGroupView> Groups, IReadOnlyList<PermissionView> Permissions);

/// <summary>A permission row.</summary>
public sealed record PermissionView(PermissionId Permission, PermissionKind Kind, int Depth);
