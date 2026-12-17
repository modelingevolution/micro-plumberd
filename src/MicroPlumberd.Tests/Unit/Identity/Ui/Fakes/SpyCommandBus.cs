using MicroPlumberd;

namespace MicroPlumberd.Tests.Unit.Identity.Ui.Fakes;

public sealed class SpyCommandBus : ICommandBus
{
    public List<(object RecipientId, object Command)> Sent { get; } = new();

    public List<TimeSpan?> Timeouts { get; } = new();

    public Func<Exception>? Throws { get; set; }

    public Task SendAsync(object recipientId, object command, TimeSpan? timeout = null,
        bool fireAndForget = false, CancellationToken token = default)
    {
        Sent.Add((recipientId, command));
        Timeouts.Add(timeout);
        if (Throws is { } t) throw t();
        return Task.CompletedTask;
    }

    public Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null,
        bool fireAndForget = true, CancellationToken token = default)
    {
        Sent.Add((recipientId, command));
        Timeouts.Add(timeout);
        return Task.CompletedTask;
    }

    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
