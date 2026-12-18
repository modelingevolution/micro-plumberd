namespace MicroPlumberd.Services;

/// <summary>
/// Defines a contract for providing command handler startup metadata.
/// </summary>
interface ICommandHandlerStarter
{
    /// <summary>
    /// Gets the collection of command types that the handler can process.
    /// </summary>
    IEnumerable<Type> CommandTypes { get; }
    /// <summary>
    /// Gets the type of the command handler.
    /// </summary>
    Type HandlerType { get; }
    /// <summary>
    /// Gets a value indicating whether the handler is scoped.
    /// </summary>
    bool Scoped { get; }
    /// <summary>How the handler's commands run against each other, from its <see cref="CommandHandlerAttribute"/>.</summary>
    Concurrency Concurrency { get; }
}