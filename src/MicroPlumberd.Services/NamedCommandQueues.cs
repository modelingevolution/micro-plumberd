namespace MicroPlumberd.Services;

/// <summary>
/// Named command queues: per queue name, the commands run one after another in the order <see cref="Enqueue"/> was called.
/// <see cref="Enqueue"/> takes the command's place synchronously, in the call, and returns at once. A
/// <see cref="CommandHandlerService"/> has its own set, called from the subscription's delivery, so the order of a queue is
/// the order of the store; the direct path has one set per container (<see cref="DirectHandlerInvocationCommandBus"/>), so
/// the order of a queue is the order of the sends.
/// </summary>
/// <remarks>
/// A queue is a chain of tasks, not a thread: an idle queue costs nothing and is forgotten when its last command ends,
/// so a queue per aggregate does not grow the table. A command that throws ends its own turn and never blocks the next.
/// </remarks>
internal sealed class NamedCommandQueues
{
    /// <summary>The metadata property the queue's name travels in, beside <c>RecipientId</c> and <c>SessionId</c>.</summary>
    internal const string MetadataProperty = "Queue";

    /// <summary>The queue of a recipient's commands handled by <see cref="Concurrency.PerRecipient"/> handlers.</summary>
    internal static string RecipientQueue(string recipientId) => $"recipient/{recipientId}";

    private readonly object _gate = new();
    private readonly Dictionary<string, Task> _tails = new(StringComparer.Ordinal);

    /// <summary>How many queues have a command running or waiting.</summary>
    public int ActiveQueues
    {
        get { lock (_gate) return _tails.Count; }
    }

    /// <summary>Puts <paramref name="work"/> at the end of the queue <paramref name="queue"/>.</summary>
    /// <returns>The task of this command's turn: it ends when the work has ended, and never faults.</returns>
    public Task Enqueue(string queue, Func<Task> work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queue);
        ArgumentNullException.ThrowIfNull(work);

        Task turn;
        lock (_gate)
        {
            var previous = _tails.GetValueOrDefault(queue) ?? Task.CompletedTask;
            // Task.Run: the work never starts inside the lock or on the caller (the subscription's delivery).
            turn = Task.Run(() => RunAfter(previous, queue, work));
            _tails[queue] = turn;
        }

        // The queue is idle again when this turn was its last: forget it.
        _ = turn.ContinueWith(static (t, state) =>
        {
            var (self, name) = ((NamedCommandQueues, string))state!;
            lock (self._gate)
                if (self._tails.TryGetValue(name, out var tail) && ReferenceEquals(tail, t))
                    self._tails.Remove(name);
        }, (this, queue), TaskScheduler.Default);

        return turn;
    }

    private static async Task RunAfter(Task previous, string queue, Func<Task> work)
    {
        await previous.ConfigureAwait(false);   // a turn never faults, so this never throws
        try
        {
            await work().ConfigureAwait(false);
        }
        catch
        {
            // The work reports its own failure (the command's answer, the error policy). A queue only orders.
        }
    }
}
