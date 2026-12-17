using KurrentDB.Client;

namespace MicroPlumberd.Services;

/// <summary>
/// Starts and configures state event handler subscriptions that read from the end of streams.
/// </summary>
/// <typeparam name="THandler">The type of event handler to start.</typeparam>
class EventStateHandlerStarter<THandler>(IPlumber plumber) : IEventHandlerStarter
    where THandler : class, IEventHandler, ITypeRegister
{

    private FromRelativeStreamPosition _relativeStartPosition;

    /// <inheritdoc/>
    public Type HandlerType => typeof(THandler);

    /// <inheritdoc/>
    public async Task Start(CancellationToken stoppingToken)
    {
        await plumber.SubscribeStateEventHandler<THandler>(start:_relativeStartPosition, token: stoppingToken);
    }

    /// <summary>
    /// Configures the state event handler with a relative stream position.
    /// </summary>
    /// <param name="start">The relative stream position to start reading from.</param>
    /// <returns>This starter instance for method chaining.</returns>
    public EventStateHandlerStarter<THandler> Configure(FromRelativeStreamPosition? start = null)
    {
        this._relativeStartPosition = start ?? FromRelativeStreamPosition.End - 1;
        return this;
    }

}
