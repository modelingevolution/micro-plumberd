namespace MicroPlumberd;

/// <summary>
/// Represents a command bus for sending commands.
/// </summary>
public interface ICommandBus : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Sends a command synchronously to the specified recipient - command handler. It waits for the response.
    /// </summary>
    /// <param name="recipientId">The ID of the recipient.</param>
    /// <param name="command">The command to send.</param>
    /// <param name="token"></param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task SendAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = false, CancellationToken token = default);

    /// <summary>
    /// Queues a command async to be processed by the specified recipient - command handler, in another session. Timeout id be default disabled. the default is fire and forget.
    /// </summary>
    /// <param name="recipientId">The ID of the recipient to process the command.</param>
    /// <param name="command">The command to be queued for processing.</param>
    /// <param name="token">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <remarks>
    /// This method queues the command for later processing, ensuring it is sent to the appropriate recipient.
    /// </remarks>
    Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = true,  CancellationToken token = default);

    /// <summary>
    /// Sends a command to a NAMED queue: the handler executes the commands of that queue one after another, in the order
    /// they were appended to the store; a command starts only when the previous command of that queue has ended. Different
    /// queues, and commands sent without a queue, run side by side. There is no default queue: ordered execution exists only
    /// for a queue that was named.
    /// </summary>
    /// <param name="recipientId">The ID of the recipient.</param>
    /// <param name="command">The command to send.</param>
    /// <param name="queue">The queue the command is executed in (<see cref="CommandQueue"/>; a string converts to one).
    /// To send WITHOUT a queue use the overload without this parameter: there is no default queue.</param>
    /// <param name="timeout">How long to wait for the answer. The clock also runs while the command waits in its queue.</param>
    /// <param name="fireAndForget">True returns after the append, without waiting for the handler.</param>
    /// <param name="token">A cancellation token.</param>
    /// <remarks>Implemented with a default so an existing implementation of this interface still compiles and loads; a bus
    /// that does not carry the queue to the handler must not pretend to: the default refuses.</remarks>
    Task SendAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = false, CancellationToken token = default)
        => throw new NotSupportedException($"{GetType().Name} does not support named command queues.");

    /// <summary>
    /// Queues a command (another session; fire and forget by default) to a NAMED queue. See
    /// <see cref="SendAsync(object, object, CommandQueue, TimeSpan?, bool, CancellationToken)"/>.
    /// </summary>
    Task QueueAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = true, CancellationToken token = default)
        => throw new NotSupportedException($"{GetType().Name} does not support named command queues.");
}
