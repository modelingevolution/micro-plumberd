namespace MicroPlumberd.Services;

/// <summary>
/// A check that runs before every command handler, in the same place as the data-annotation validation
/// (<see cref="CommandHandlerAttributeValidator{T}"/>), so it holds for every door the command comes through.
/// Register implementations in DI; a check refuses a command by throwing.
/// </summary>
public interface ICommandHandlerCheck
{
    /// <summary>Throws when <paramref name="command"/> may not run; returns when it may.</summary>
    void Check(object command);
}
