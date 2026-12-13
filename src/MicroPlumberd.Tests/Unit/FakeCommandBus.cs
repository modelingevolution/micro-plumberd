namespace MicroPlumberd.Tests.Unit;

/// <summary>
/// A fake <see cref="ICommandBus"/> that records calls and implements only the two original methods: its queue overloads are the interface's defaults.
/// </summary>
public class FakeCommandBus : ICommandBus
{
    public List<(object RecipientId, object Command)> SentCommands { get; } = new();
    public List<(object RecipientId, object Command)> QueuedCommands { get; } = new();

    public Task SendAsync(object recipientId, object command, TimeSpan? timeout = null,
        bool fireAndForget = false, CancellationToken token = default)
    {
        SentCommands.Add((recipientId, command));
        return Task.CompletedTask;
    }

    public Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null,
        bool fireAndForget = true, CancellationToken token = default)
    {
        QueuedCommands.Add((recipientId, command));
        return Task.CompletedTask;
    }

    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
