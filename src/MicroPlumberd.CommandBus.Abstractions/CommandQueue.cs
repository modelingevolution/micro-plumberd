namespace MicroPlumberd;

/// <summary>
/// Identifies a command queue. Commands sent to the same queue are executed by their handler ONE AFTER ANOTHER, in the
/// order they were appended to the store; a command starts only when the previous command of that queue has ended
/// (executed or failed). Different queues, and commands sent without a queue, run side by side.
/// </summary>
/// <remarks>
/// <para>There is no default queue: ordered execution exists only for a queue that was named. A command sent without a
/// <see cref="CommandQueue"/> is executed as before, concurrently with everything else.</para>
/// <para>The name is the whole identity. To order the commands of one aggregate and let other aggregates run in parallel,
/// put its id in the name: <c>new CommandQueue($"program-edit/{programId}")</c>.</para>
/// </remarks>
public readonly record struct CommandQueue
{
    /// <summary>Creates a queue identity.</summary>
    /// <param name="name">The queue's name. Not null, not empty, not white space.</param>
    public CommandQueue(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>The queue's name. Null only for <c>default(CommandQueue)</c>, which is not a queue and is refused by every send.</summary>
    public string Name { get; }

    /// <summary>The name, or an <see cref="ArgumentException"/> for <c>default(CommandQueue)</c>: there is no default queue.</summary>
    public string NameOrThrow() =>
        Name ?? throw new ArgumentException("A command queue has a name: default(CommandQueue) is not a queue.");

    /// <summary>A string is a queue's name: <c>bus.SendAsync(id, command, queue: "program-edit/7")</c>. Null, empty or white space throws.</summary>
    public static implicit operator CommandQueue(string name) => new(name);

    /// <inheritdoc/>
    public override string ToString() => Name;
}
