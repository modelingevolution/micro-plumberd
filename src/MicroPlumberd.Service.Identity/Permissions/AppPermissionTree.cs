namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// The app's permission tree: the commands of its registered command handlers (Write) and its registered event
/// handlers (Read), grouped by its <c>permissions.yaml</c>.
/// </summary>
/// <remarks>Its parts are internal to MicroPlumberd, so <c>AddPermissionTree</c> registers it from them.</remarks>
public sealed class AppPermissionTree
{
    private readonly PermissionTreeSource _app;
    private readonly IEnumerable<ICommandHandlerStarter> _commandHandlers;
    private readonly IEnumerable<IEventHandlerStarter> _eventHandlers;

    internal AppPermissionTree(PermissionTreeSource app, IEnumerable<ICommandHandlerStarter> commandHandlers,
        IEnumerable<IEventHandlerStarter> eventHandlers)
    {
        _app = app;
        _commandHandlers = commandHandlers;
        _eventHandlers = eventHandlers;
    }

    /// <summary>Builds the tree.</summary>
    public PermissionTreeDefined Build()
    {
        using var yaml = _app.OpenPermissionsYaml();
        return PermissionTreeBuilder.Build(
            _commandHandlers.SelectMany(x => x.CommandTypes),
            _eventHandlers.Select(x => x.HandlerType),
            yaml);
    }
}
