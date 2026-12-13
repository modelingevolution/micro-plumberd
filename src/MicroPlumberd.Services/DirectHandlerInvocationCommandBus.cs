using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MicroPlumberd.Services;

/// <summary>
/// Executes a command whose type declares <see cref="DirectHandlerInvocationAttribute"/> by its handler, inside the send:
/// <see cref="ICommandHandler{TCommand}"/> is resolved in the sender's process and called; nothing is appended to the event
/// store and no queue is passed. Every other command, and every send that names a <see cref="CommandQueue"/>, goes to the
/// store-backed bus this one decorates. Registered by <c>AddPlumberd()</c>.
/// </summary>
/// <remarks>
/// <para>Whether a type declares the attribute is read by reflection once per command type; later sends are one lookup.</para>
/// <para>Every direct command runs in a new dependency-injection scope, disposed when the handler returns: a singleton
/// handler resolves to its one instance, a scoped handler to a new one.</para>
/// <para>The handler runs under the sender's operation context, so the events it appends carry the sender's correlation,
/// causation and user. Its exception reaches the sender as thrown. The call returns when the handler has returned: the
/// handler takes no timeout and no token, so <c>timeout</c>, <c>fireAndForget</c> and <c>token</c> do not apply to it.</para>
/// </remarks>
/// <param name="storeBus">The bus that appends commands to the event store.</param>
/// <param name="services">The provider the handler's scope is created from.</param>
/// <param name="logger">Logs each direct invocation at debug level.</param>
internal sealed class DirectHandlerInvocationCommandBus(
    ICommandBus storeBus,
    IServiceProvider services,
    ILogger<DirectHandlerInvocationCommandBus> logger) : ICommandBus
{
    private static readonly ConcurrentDictionary<Type, bool> DeclaresDirectInvocation = new();

    /// <inheritdoc/>
    public Task SendAsync(object recipientId, object command, TimeSpan? timeout = null,
        bool fireAndForget = false, CancellationToken token = default) =>
        IsDirect(command)
            ? Invoke(recipientId, command)
            : storeBus.SendAsync(recipientId, command, timeout, fireAndForget, token);

    /// <inheritdoc/>
    public Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null,
        bool fireAndForget = true, CancellationToken token = default) =>
        IsDirect(command)
            ? Invoke(recipientId, command)
            : storeBus.QueueAsync(recipientId, command, timeout, fireAndForget, token);

    /// <inheritdoc/>
    public Task SendAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null,
        bool fireAndForget = false, CancellationToken token = default) =>
        storeBus.SendAsync(recipientId, command, queue, timeout, fireAndForget, token);

    /// <inheritdoc/>
    public Task QueueAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null,
        bool fireAndForget = true, CancellationToken token = default) =>
        storeBus.QueueAsync(recipientId, command, queue, timeout, fireAndForget, token);

    private static bool IsDirect(object command) =>
        DeclaresDirectInvocation.GetOrAdd(command.GetType(),
            static type => type.IsDefined(typeof(DirectHandlerInvocationAttribute), inherit: false));

    private async Task Invoke(object recipientId, object command)
    {
        var commandType = command.GetType();
        logger.LogDebug("Invoking the handler of {CommandType} directly for recipient {RecipientId}.", commandType.Name, recipientId);

        await using var scope = services.CreateAsyncScope();
        var handler = (ICommandHandler)scope.ServiceProvider.GetRequiredService(typeof(ICommandHandler<>).MakeGenericType(commandType));
        await handler.Execute(recipientId.ToString()!, command);
    }

    /// <summary>Owns nothing: the store-backed bus belongs to the container.</summary>
    public void Dispose() { }

    /// <summary>Owns nothing: the store-backed bus belongs to the container.</summary>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
