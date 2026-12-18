using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.App.Srv;

/// <summary>Work for a recipient: the handler takes <see cref="DelayMs"/> and writes its start and end into <see cref="QueuedWorkLog"/>
/// under <see cref="Log"/>.</summary>
public class RecipientWork
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Log { get; set; } = "";
    public string Label { get; set; } = "";
    public int DelayMs { get; set; }
    /// <summary>When set, the handler sends an <see cref="OtherRecipientWork"/> to its OWN recipient and waits for it.</summary>
    public bool ThenSendToSelfAndWait { get; set; }
    /// <summary>When set, the handler sends an <see cref="OtherRecipientWork"/> to its OWN recipient without waiting.</summary>
    public bool ThenSendToSelfFireAndForget { get; set; }
}

/// <summary>The same work, handled by a second <see cref="Concurrency.PerRecipient"/> handler class.</summary>
public class OtherRecipientWork
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Log { get; set; } = "";
    public string Label { get; set; } = "";
    public int DelayMs { get; set; }
}

/// <summary>The same work, handled by a handler that declares <see cref="Concurrency.Parallel"/>.</summary>
public class ParallelWork
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Log { get; set; } = "";
    public string Label { get; set; } = "";
    public int DelayMs { get; set; }
}

[CommandHandler(Concurrency = Concurrency.PerRecipient)]
public partial class RecipientWorkCommandHandler(ICommandBus bus)
{
    public async Task Handle(string id, RecipientWork cmd)
    {
        QueuedWorkLog.Write(cmd.Log, $"{cmd.Label} start");
        await Task.Delay(cmd.DelayMs);
        var inner = new OtherRecipientWork { Log = cmd.Log, Label = cmd.Label + "-inner" };
        if (cmd.ThenSendToSelfFireAndForget)
        {
            await bus.SendAsync(id, inner, fireAndForget: true);
            await Task.Delay(500);   // time enough for the inner command to overtake, were it not queued
        }
        if (cmd.ThenSendToSelfAndWait)
        {
            try
            {
                await bus.SendAsync(id, inner);
                QueuedWorkLog.Write(cmd.Log, $"{cmd.Label} inner sent");
            }
            catch (InvalidOperationException)
            {
                QueuedWorkLog.Write(cmd.Log, $"{cmd.Label} refused");
            }
        }
        QueuedWorkLog.Write(cmd.Log, $"{cmd.Label} end");
    }
}

[CommandHandler(Concurrency = Concurrency.PerRecipient)]
public partial class OtherRecipientWorkCommandHandler
{
    public async Task Handle(string id, OtherRecipientWork cmd)
    {
        QueuedWorkLog.Write(cmd.Log, $"{cmd.Label} start");
        await Task.Delay(cmd.DelayMs);
        QueuedWorkLog.Write(cmd.Log, $"{cmd.Label} end");
    }
}

[CommandHandler(Concurrency = Concurrency.Parallel)]
public partial class ParallelWorkCommandHandler
{
    public async Task Handle(string id, ParallelWork cmd)
    {
        QueuedWorkLog.Write(cmd.Log, $"{cmd.Label} start");
        await Task.Delay(cmd.DelayMs);
        QueuedWorkLog.Write(cmd.Log, $"{cmd.Label} end");
    }
}
