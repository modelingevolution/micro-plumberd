namespace MicroPlumberd;

/// <summary>
/// Declares that a command is executed by a direct handler invocation: <see cref="ICommandBus.SendAsync(object, object, TimeSpan?, bool, CancellationToken)"/>
/// resolves the command's handler in the sender's process and executes it inside the call. Nothing is appended to the
/// event store.
/// </summary>
/// <remarks>
/// <para>A command without this attribute goes through the event store to its handler's host, as always.</para>
/// <para>The call returns when the handler has returned. The handler runs in a new dependency-injection scope, under the
/// sender's operation context, and its exception reaches the sender as thrown.</para>
/// <para>Sent without a queue, the command starts at once (a Stop). Sent to a <see cref="CommandQueue"/>, it stays direct and
/// waits in an in-memory queue of that name in the sender's process: its handler starts when the queue's previous command has
/// ended. That queue does not order it against commands sent through the event store to a queue of the same name.</para>
/// </remarks>
/// <example>
/// <code>
/// [DirectHandlerInvocation]
/// public record StopRobot { public Guid Id { get; init; } = Guid.NewGuid(); }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class DirectHandlerInvocationAttribute : Attribute;
