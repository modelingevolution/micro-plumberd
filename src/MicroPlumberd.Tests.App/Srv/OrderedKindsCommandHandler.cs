using System.Collections.Concurrent;
using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.App.Srv;

// Four command TYPES of one handler, for the named-queue order test across types (NamedQueueOrderAcrossTypesIntegrationTests).
public class OrderedKindA { public Guid Id { get; set; } = Guid.NewGuid(); public int Index { get; set; } }
public class OrderedKindB { public Guid Id { get; set; } = Guid.NewGuid(); public int Index { get; set; } }
public class OrderedKindC { public Guid Id { get; set; } = Guid.NewGuid(); public int Index { get; set; } }
public class OrderedKindD { public Guid Id { get; set; } = Guid.NewGuid(); public int Index { get; set; } }

/// <summary>The send indices the handler was entered with, in order, per test key.</summary>
public static class OrderedKindsLog
{
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<int>> Logs = new();
    public static void Write(string key, int index) => Logs.GetOrAdd(key, _ => new()).Enqueue(index);
    public static int[] Read(string key) => Logs.TryGetValue(key, out var q) ? q.ToArray() : [];
}

[CommandHandler]
public partial class OrderedKindsCommandHandler
{
    public Task Handle(string id, OrderedKindA cmd) { OrderedKindsLog.Write(id, cmd.Index); return Task.CompletedTask; }
    public Task Handle(string id, OrderedKindB cmd) { OrderedKindsLog.Write(id, cmd.Index); return Task.CompletedTask; }
    public Task Handle(string id, OrderedKindC cmd) { OrderedKindsLog.Write(id, cmd.Index); return Task.CompletedTask; }
    public Task Handle(string id, OrderedKindD cmd) { OrderedKindsLog.Write(id, cmd.Index); return Task.CompletedTask; }
}
