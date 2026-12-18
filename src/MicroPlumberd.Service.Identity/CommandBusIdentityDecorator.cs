using Microsoft.AspNetCore.Identity;

namespace MicroPlumberd.Services.Identity
{
    /// <summary>
    /// Internal implementation of <see cref="IUserAuthContext"/> using function delegates.
    /// </summary>
    class UserAuthContextFunc(Func<IServiceProvider, Flow, Task<string>> Func, Func<IServiceProvider, ValueTask<Flow>> Flow, IServiceProvider sp) : IUserAuthContext
    {
        /// <summary>
        /// Gets the current user's unique identifier.
        /// </summary>
        /// <returns>The unique identifier of the current user.</returns>
        public async Task<string> GetCurrentUserId() => await Func(sp, await GetCurrentFlow());

        /// <summary>
        /// Gets the current flow context.
        /// </summary>
        /// <returns>The current flow context.</returns>
        public ValueTask<Flow> GetCurrentFlow() => Flow(sp);
    }
    /// <summary>
    /// Represents a context for user authentication, providing methods to interact with 
    /// the current user's authentication state and retrieve user-specific information.
    /// </summary>
    public interface IUserAuthContext
    {
        /// <summary>
        /// Retrieves the current user's unique identifier.
        /// </summary>
        /// <returns>
        /// A <see cref="Task{TResult}"/> representing the asynchronous operation, 
        /// with the result being the unique identifier of the current user as a <see cref="string"/>.
        /// </returns>
        Task<string> GetCurrentUserId();

        /// <summary>
        /// Retrieves the current flow context.
        /// </summary>
        /// <returns>A <see cref="ValueTask{TResult}"/> representing the asynchronous operation, with the result being the current <see cref="Flow"/>.</returns>
        ValueTask<Flow> GetCurrentFlow();
    }

    /// <summary>
    /// Decorator for <see cref="ICommandBus"/> that automatically sets the current user ID in the operation context for all commands.
    /// </summary>
    class CommandBusIdentityDecorator(ICommandBus commandBus, IUserAuthContext auth, HandlerScope scope) : ICommandBus
    {
        /// <summary>
        /// A door's flow and user (the app's callback), or null when the send keeps the current context: in a handler's
        /// scope a command sent while a command or an event is being handled is internal (hop = the handled one's + 1) and
        /// keeps the handled one's context; and a context the app opened itself with a user (an on-behalf route) is the
        /// door's context, hop 0, checked as that user.
        /// </summary>
        private async ValueTask<(Flow Flow, string? User)?> Door() =>
            OperationContext.Current is { } current && (scope.KeepsAmbientContext || OpenedByTheApp(current))
                ? null
                : (await auth.GetCurrentFlow(), await auth.GetCurrentUserId());

        /// <summary>
        /// The app opened <paramref name="context"/> and named its user. Every context the plumbing opens to run a handler
        /// carries a hop (the store path, a subscription, the direct path); one the app opened carries none. The flow cannot
        /// tell them apart: the direct path gives the handler the sender's flow.
        /// </summary>
        private static bool OpenedByTheApp(OperationContext context) => context.GetHop() is null && context.GetUserId() is not null;

        /// <summary>
        /// Enters the operation context in the sending method itself. Synchronous on purpose: a context set inside an
        /// awaited helper is undone when the helper returns.
        /// </summary>
        private static OperationContext.ContextScope Enter((Flow Flow, string? User)? door)
        {
            if (door is not { } d) return OperationContext.GetOrCreate(Flow.Component);
            // A door's send starts a context of its own, also inside the async flow of a handler (hop 0, the callback's user).
            OperationContext.ClearContext();
            var context = OperationContext.GetOrCreate(d.Flow);
            context.cx.SetUserId(d.User);
            return context;
        }

        /// <inheritdoc/>
        public async Task SendAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = false,
            CancellationToken token = default)
        {
            using var context = Enter(await Door());
            await commandBus.SendAsync(recipientId, command, queue, timeout, fireAndForget, token);
        }

        /// <inheritdoc/>
        public async Task QueueAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = true,
            CancellationToken token = default)
        {
            using var context = Enter(await Door());
            await commandBus.QueueAsync(recipientId, command, queue, timeout, fireAndForget, token);
        }

        /// <summary>
        /// Sends a command asynchronously to a recipient, automatically setting the current user ID in the operation context.
        /// </summary>
        /// <param name="recipientId">The identifier of the command recipient.</param>
        /// <param name="command">The command to send.</param>
        /// <param name="timeout">Optional timeout for the command execution.</param>
        /// <param name="fireAndForget">Indicates whether to wait for command completion.</param>
        /// <param name="token">Cancellation token for the operation.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        public async Task SendAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = false,
            CancellationToken token = default)
        {
            using var context = Enter(await Door());
            await commandBus.SendAsync(recipientId, command, timeout, fireAndForget, token);
        }

        /// <summary>
        /// Queues a command asynchronously for a recipient, automatically setting the current user ID in the operation context.
        /// </summary>
        /// <param name="recipientId">The identifier of the command recipient.</param>
        /// <param name="command">The command to queue.</param>
        /// <param name="timeout">Optional timeout for the command execution.</param>
        /// <param name="fireAndForget">Indicates whether to wait for command completion. Defaults to true.</param>
        /// <param name="token">Cancellation token for the operation.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        public async Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null,
            bool fireAndForget = true,
            CancellationToken token = default)
        {
            using var context = Enter(await Door());
            await commandBus.QueueAsync(recipientId, command, timeout, fireAndForget, token);
        }

        /// <summary>
        /// Disposes of resources used by the command bus decorator.
        /// </summary>
        public void Dispose()
        {

        }

        /// <summary>
        /// Asynchronously disposes of resources used by the command bus decorator.
        /// </summary>
        /// <returns>A task representing the asynchronous disposal operation.</returns>
        public async ValueTask DisposeAsync()
        {

        }
    }
}
