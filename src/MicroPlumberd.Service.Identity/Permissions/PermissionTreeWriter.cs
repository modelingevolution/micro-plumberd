using KurrentDB.Client;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// At startup: builds the app's permission tree from its registered command handlers and event handlers and its
/// <c>permissions.yaml</c>, and appends <see cref="PermissionTreeDefined"/> only if the tree differs from the last one
/// in the app's stream, or there is none.
/// </summary>
internal sealed class PermissionTreeWriter(IPlumberInstance plumber, PermissionTreeSource app, AppPermissionTree tree)
    : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => WriteIfChanged(tree.Build(), stoppingToken);

    /// <summary>Appends <paramref name="tree"/> unless the last tree in the app's stream is the same.</summary>
    internal async Task WriteIfChanged(PermissionTreeDefined tree, CancellationToken token)
    {
        var stream = $"{PermissionTreeStream.Category}-{app.Name}";
        await foreach (var (last, _) in plumber.ReadEventsOfType<PermissionTreeDefined>(stream, StreamPosition.End,
                           Direction.Backwards, 1, token))
            if (last.IsSameTreeAs(tree)) return;

        await plumber.AppendEvent(tree, app.Name, token: token);
    }
}

/// <summary>The category of the permission-tree streams: one stream per app, <c>PermissionTree-{app}</c>.</summary>
public static class PermissionTreeStream
{
    /// <summary>The stream category, the <see cref="OutputStreamAttribute"/> of <see cref="PermissionTreeDefined"/>.</summary>
    public const string Category = "PermissionTree";
}
