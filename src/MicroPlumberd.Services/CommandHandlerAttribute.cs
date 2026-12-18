namespace MicroPlumberd.Services;

/// <summary>
/// Marks a class for command-handler code generation. The class has methods with the signature
/// <code>
/// public async Task Handle(Guid id, YourFancyCommand cmd) { /* ... */ }
/// </code>
/// where the id can be any parsable class or struct.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public class CommandHandlerAttribute : Attribute
{
    /// <summary>
    /// How the handler's commands run against each other; <see cref="Services.Concurrency.Parallel"/> by default.
    /// <see cref="Services.Concurrency.PerRecipient"/>: the commands to one recipient run one after another in store order,
    /// in the queue <c>recipient/{RecipientId}</c> of the handler's process, shared by every PerRecipient handler there.
    /// </summary>
    /// <remarks>
    /// <para>A sender's named <see cref="CommandQueue"/> wins: such a command runs in that queue.</para>
    /// <para>A handler running in a recipient's queue that sends a command of a PerRecipient handler of its own process to
    /// the SAME recipient and waits for it would wait for itself: that send is refused with an
    /// <see cref="InvalidOperationException"/> (as a wait on its own named queue is). Fire-and-forget is fine: the command
    /// runs after the current one.</para>
    /// <para>Store path only: a <c>[DirectHandlerInvocation]</c> command runs inside the send and is not queued by this.</para>
    /// </remarks>
    public Concurrency Concurrency { get; set; } = Concurrency.Parallel;
}
