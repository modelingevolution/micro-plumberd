using System.Collections.Concurrent;
using MicroPlumberd.Utils;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Services;

/// <summary>
/// Executes a command whose type declares <see cref="DirectHandlerInvocationAttribute"/> by its handler, inside the send:
/// <see cref="ICommandHandler{TCommand}"/> is resolved in the sender's process and called; nothing is appended to the event
/// store. Every other command goes to the store-backed bus this one decorates. Registered by <c>AddPlumberd()</c>.
/// </summary>
/// <remarks>
/// <para>A direct command sent without a queue starts at once. A direct command sent to a <see cref="CommandQueue"/> takes its
/// place in the in-memory queue of that name, in the call, and its handler starts when the queue's previous command has
/// ended; the call returns when its own handler has returned. These queues order the direct commands of one container; they
/// do not order them against store-path commands sent to a queue of the same name, which the handler's host orders.</para>
/// <para>Whether a type declares the attribute is read by reflection once per command type; later sends are one lookup.</para>
/// <para>Every direct command runs in a new dependency-injection scope, disposed when the handler returns: a singleton
/// handler resolves to its one instance, a scoped handler to a new one.</para>
/// <para>The handler runs under a copy of the sender's operation context, as on the store path: the events it appends carry the
/// sender's user and correlation (the command's id when the sender has none), and the command's id as causation. Its exception reaches the sender as thrown. The call returns when the handler has returned: the
/// handler takes no timeout and no token, so <c>timeout</c>, <c>fireAndForget</c> and <c>token</c> do not apply to it.</para>
/// </remarks>
/// <param name="storeBus">The bus that appends commands to the event store.</param>
/// <param name="services">The provider the handler's scope is created from.</param>
/// <param name="queues">The in-memory named queues of the direct path: one set per container, shared by every scope's bus.</param>
internal sealed class DirectHandlerInvocationCommandBus(ICommandBus storeBus, IServiceProvider services, NamedCommandQueues queues)
    : ICommandBus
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
        IsDirect(command)
            ? InvokeInQueue(queue.NameOrThrow(), recipientId, command)
            : storeBus.SendAsync(recipientId, command, queue, timeout, fireAndForget, token);

    /// <inheritdoc/>
    public Task QueueAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null,
        bool fireAndForget = true, CancellationToken token = default) =>
        IsDirect(command)
            ? InvokeInQueue(queue.NameOrThrow(), recipientId, command)
            : storeBus.QueueAsync(recipientId, command, queue, timeout, fireAndForget, token);

    private static bool IsDirect(object command) =>
        DeclaresDirectInvocation.GetOrAdd(command.GetType(),
            static type => type.IsDefined(typeof(DirectHandlerInvocationAttribute), inherit: false));

    /// <summary>Takes the command's place in <paramref name="queue"/> before the first await, so the order of sends is the order of the queue.</summary>
    private async Task InvokeInQueue(string queue, object recipientId, object command)
    {
        Task? handled = null;
        await queues.Enqueue(queue, () => handled = Invoke(recipientId, command));
        await handled!;   // the queue's turn never faults: the handler's own task carries its outcome to the sender
    }

    private async Task Invoke(object recipientId, object command)
    {
        // The handler sees a copy of the sender's context (its flow and values) with the correlation the command starts when the
        // sender has none and the command as the causation, as the store path gives it; the sender's context is unchanged.
        // A command whose id is not a Guid gets neither.
        var sender = OperationContext.Current;
        OperationContext.ClearContext();
        using var copy = OperationContext.GetOrCreate(sender?.Flow ?? Flow.Component);
        var context = copy.cx;
        if (sender != null) context.ImportFrom(sender);
        context.SetHop(sender?.GetHop() is { } parent ? parent + 1 : 0);
        if (IdDuckTyping.Instance.GetId(command) is Guid id)
            context.SetCorrelationId(context.GetCorrelationId() ?? id).SetCausationId(id);

        await using var scope = services.CreateHandlerScope();
        var handler = (ICommandHandler)scope.ServiceProvider.GetRequiredService(typeof(ICommandHandler<>).MakeGenericType(command.GetType()));
        await handler.Execute(recipientId.ToString()!, command);
    }

    /// <summary>Owns nothing: the store-backed bus belongs to the container.</summary>
    public void Dispose() { }

    /// <summary>Owns nothing: the store-backed bus belongs to the container.</summary>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
