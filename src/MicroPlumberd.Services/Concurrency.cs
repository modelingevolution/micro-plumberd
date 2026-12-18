namespace MicroPlumberd.Services;

/// <summary>
/// How the commands of a command handler run against each other, declared on the handler:
/// <c>[CommandHandler(Concurrency = Concurrency.PerRecipient)]</c>.
/// </summary>
public enum Concurrency
{
    /// <summary>The default: each command starts as it is delivered and runs beside every other command.</summary>
    Parallel,

    /// <summary>
    /// The commands sent to ONE recipient run one after another, in store order, across every <see cref="PerRecipient"/>
    /// handler of the process; commands to different recipients run side by side. A command the sender put in a named
    /// <see cref="CommandQueue"/> runs in that queue instead.
    /// </summary>
    PerRecipient
}
