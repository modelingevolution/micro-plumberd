namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>The app's stored permission tree: the last <see cref="PermissionTreeDefined"/> of the app's stream.</summary>
[EventHandler]
public partial class PermissionTreeModel(PermissionTreeSource app)
{
    /// <summary>The stored tree; empty until the app's first tree is read.</summary>
    public PermissionTreeDefined Tree { get; private set; } = new() { Groups = [], Permissions = [] };

    private Task Given(Metadata m, PermissionTreeDefined ev)
    {
        if (m.StreamId<string>() == app.Name) Tree = ev;
        return Task.CompletedTask;
    }
}
