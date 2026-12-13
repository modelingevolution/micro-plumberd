namespace MicroPlumberd;

/// <summary>
/// Declares that a command is executed by a direct handler invocation: <see cref="ICommandBus.SendAsync(object, object, TimeSpan?, bool, CancellationToken)"/>
/// resolves the command's handler in the sender's process and executes it inside the call. Nothing is appended to the
/// event store, and the command waits behind no other command.
/// </summary>
/// <remarks>
/// <para>A command without this attribute goes through the event store to its handler's host, as always.</para>
/// <para>The call returns when the handler has returned. The handler runs in a new dependency-injection scope, under the
/// sender's operation context, and its exception reaches the sender as thrown.</para>
/// <para>A send that names a <see cref="CommandQueue"/> goes through the event store to that queue, with or without this attribute.</para>
/// </remarks>
/// <example>
/// <code>
/// [DirectHandlerInvocation]
/// public record StopRobot { public Guid Id { get; init; } = Guid.NewGuid(); }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class DirectHandlerInvocationAttribute : Attribute;
