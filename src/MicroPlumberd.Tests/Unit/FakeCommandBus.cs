namespace MicroPlumberd.Tests.Unit;

/// <summary>
/// A fake <see cref="ICommandBus"/> that records what is sent to it and implements only the two original methods: its queue overloads are the interface's defaults.
/// </summary>
public class FakeCommandBus : ICommandBus
{
    public List<(object RecipientId, object Command)> SentCommands { get; } = new();

    public Task SendAsync(object recipientId, object command, TimeSpan? timeout = null,
        bool fireAndForget = false, CancellationToken token = default)
    {
        SentCommands.Add((recipientId, command));
        return Task.CompletedTask;
    }

    public Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null,
        bool fireAndForget = true, CancellationToken token = default) => Task.CompletedTask;

    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
