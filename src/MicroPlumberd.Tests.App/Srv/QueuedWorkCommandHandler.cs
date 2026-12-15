using System.Collections.Concurrent;
using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.App.Srv;

/// <summary>A command whose handler takes <see cref="DelayMs"/> and writes its start and end into <see cref="QueuedWorkLog"/>.</summary>
public class QueuedWork
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Label { get; set; } = "";
    public int DelayMs { get; set; }
    /// <summary>When set, the handler sends one more command to this queue and WAITS for it.</summary>
    public string? ThenSendAndWaitOnQueue { get; set; }
}

/// <summary>
/// A command that carries an OBJECT, not ids and values: its <see cref="Part"/> is of an abstract type. Sent, it is written to the store
/// (System.Text.Json writes the declared type's members); read back, it cannot be created (System.Text.Json does not create an abstract
/// type). The shape of the reported fault: rocket-welder2's MoveProgramBlock carried the block it named (BlockRef.Unchanged, an abstract
/// record Block).
/// </summary>
public class QueuedWorkCarryingAPart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Label { get; set; } = "";
    public QueuedWorkPart? Part { get; set; }
}

/// <summary>The object a <see cref="QueuedWorkCarryingAPart"/> carries.</summary>
public abstract record QueuedWorkPart;

/// <summary>A <see cref="QueuedWorkPart"/> the sender has.</summary>
public sealed record QueuedWorkBolt(string Size) : QueuedWorkPart;

/// <summary>What the handlers of one test did, in order. Keyed by the test's own key so parallel tests do not mix.</summary>
public static class QueuedWorkLog
{
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<string>> Logs = new();
    public static void Write(string key, string line) => Logs.GetOrAdd(key, _ => new()).Enqueue(line);
    public static string[] Read(string key) => Logs.TryGetValue(key, out var q) ? q.ToArray() : [];
}

[CommandHandler]
public partial class QueuedWorkCommandHandler(ICommandBus bus)
{
    public async Task Handle(string id, QueuedWork cmd)
    {
        QueuedWorkLog.Write(id, $"{cmd.Label} start");
        await Task.Delay(cmd.DelayMs);
        if (cmd.ThenSendAndWaitOnQueue is { } queue)
        {
            try
            {
                await bus.SendAsync(id, new QueuedWork { Label = cmd.Label + "-inner" }, queue);
                QueuedWorkLog.Write(id, $"{cmd.Label} inner sent");
            }
            catch (InvalidOperationException)
            {
                QueuedWorkLog.Write(id, $"{cmd.Label} refused");
            }
        }
        QueuedWorkLog.Write(id, $"{cmd.Label} end");
    }

    public Task Handle(string id, QueuedWorkCarryingAPart cmd)
    {
        QueuedWorkLog.Write(id, $"{cmd.Label} handled");
        return Task.CompletedTask;
    }
}
