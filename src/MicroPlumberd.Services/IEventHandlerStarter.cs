namespace MicroPlumberd.Services;

/// <summary>
/// Defines a contract for starting event handler subscriptions.
/// </summary>
interface IEventHandlerStarter
{
    /// <summary>
    /// Starts the event handler subscription.
    /// </summary>
    /// <param name="stoppingToken">A cancellation token to stop the subscription.</param>
    /// <returns>A task representing the asynchronous start operation.</returns>
    Task Start(CancellationToken stoppingToken);
    /// <summary>
    /// Gets the type of the event handler (the read model or processor) this starter subscribes.
    /// </summary>
    Type HandlerType { get; }
}
