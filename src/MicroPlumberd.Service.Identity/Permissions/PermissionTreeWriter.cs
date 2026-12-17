using KurrentDB.Client;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// At startup: builds the app's permission tree from its registered command handlers and event handlers and its
/// <c>permissions.yaml</c>, and appends <see cref="PermissionTreeDefined"/> only if the tree differs from the last one
/// in the app's stream, or there is none (epic 169 README § "At startup the tree is written").
/// </summary>
internal sealed class PermissionTreeWriter(
    IPlumberInstance plumber,
    PermissionTreeSource app,
    IEnumerable<ICommandHandlerStarter> commandHandlers,
    IEnumerable<IEventHandlerStarter> eventHandlers) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => WriteIfChanged(BuildTree(), stoppingToken);

    /// <summary>The tree of the commands and read models registered in this app, grouped by its <c>permissions.yaml</c>.</summary>
    internal PermissionTreeDefined BuildTree()
    {
        using var yaml = app.OpenPermissionsYaml();
        return PermissionTreeBuilder.Build(
            commandHandlers.SelectMany(x => x.CommandTypes),
            eventHandlers.Select(x => x.HandlerType),
            yaml);
    }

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
