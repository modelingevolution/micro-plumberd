using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Services;

/// <summary>
/// Says whether a send through this scope's <see cref="ICommandBus"/> is internal. In a scope created to run a handler it
/// is: the send keeps the handled command's or event's operation context (hop + 1, its user). Any other scope (a circuit,
/// a request, an app's own) is a door: its send starts a context of its own (hop 0), or keeps one the app opened with a
/// user (CommandBusIdentityDecorator). With a singleton bus
/// (<c>scopedCommandBus: false</c>) there is no door scope: the one bus keeps an ambient context, as it always did.
/// Known limit: a send from a scope a handler opens itself is not recognised as internal; on the direct path inside a
/// request it is checked as the request's user. A handler sends on its own (constructor-injected) bus.
/// </summary>
public sealed class HandlerScope
{
    private readonly bool _known;

    /// <param name="known">False with a singleton bus: no scope there tells a handler from a door.</param>
    internal HandlerScope(bool known) => _known = known;

    /// <summary>True in a scope created to run a command or event handler; never with a singleton bus.</summary>
    public bool IsHandler { get; private set; }

    /// <summary>A send keeps the ambient operation context: in a handler's scope, and with a singleton bus (as before hops).</summary>
    public bool KeepsAmbientContext => IsHandler || !_known;

    internal void Mark()
    {
        if (_known) IsHandler = true;
    }
}

/// <summary>Creates the scope a handler runs in.</summary>
internal static class HandlerScopeExtensions
{
    /// <summary>A new scope marked as a handler's (<see cref="HandlerScope.IsHandler"/>).</summary>
    internal static AsyncServiceScope CreateHandlerScope(this IServiceProvider services)
    {
        var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetService<HandlerScope>()?.Mark();   // registered by AddPlumberd, with the decorator that reads it
        return scope;
    }
}
