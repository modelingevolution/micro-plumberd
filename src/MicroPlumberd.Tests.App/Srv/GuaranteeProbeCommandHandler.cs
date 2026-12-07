using System.Collections.Concurrent;
using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.App.Srv;

// Four command TYPES of one handler for the delivery-guarantee tests of feature 003 (Integration/CommandOrder). Each carries the test's
// Key, so tests sharing a store never read each other's invocations, and the send Index, so order can be checked.
public class GuaranteeProbeA { public Guid Id { get; set; } = Guid.NewGuid(); public string Key { get; set; } = ""; public int Index { get; set; } }
public class GuaranteeProbeB { public Guid Id { get; set; } = Guid.NewGuid(); public string Key { get; set; } = ""; public int Index { get; set; } }
public class GuaranteeProbeC { public Guid Id { get; set; } = Guid.NewGuid(); public string Key { get; set; } = ""; public int Index { get; set; } }
public class GuaranteeProbeD { public Guid Id { get; set; } = Guid.NewGuid(); public string Key { get; set; } = ""; public int Index { get; set; } }

/// <summary>One invocation of <see cref="GuaranteeProbeCommandHandler"/>: which send (Index), which command id, which destination.</summary>
public readonly record struct GuaranteeInvocation(int Index, Guid CommandId, string Destination);

/// <summary>Every invocation, in the order the handler was entered, per test key.</summary>
public static class GuaranteeProbeLog
{
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<GuaranteeInvocation>> Logs = new();
    public static void Write(string key, GuaranteeInvocation invocation) => Logs.GetOrAdd(key, _ => new()).Enqueue(invocation);
    public static GuaranteeInvocation[] Read(string key) => Logs.TryGetValue(key, out var q) ? q.ToArray() : [];
}

/// <summary>Records each invocation under the command's key, tagged with the destination it runs in.</summary>
[CommandHandler]
public partial class GuaranteeProbeCommandHandler(GuaranteeProbeDestination destination)
{
    public Task Handle(string id, GuaranteeProbeA cmd) => Record(cmd.Key, cmd.Index, cmd.Id);
    public Task Handle(string id, GuaranteeProbeB cmd) => Record(cmd.Key, cmd.Index, cmd.Id);
    public Task Handle(string id, GuaranteeProbeC cmd) => Record(cmd.Key, cmd.Index, cmd.Id);
    public Task Handle(string id, GuaranteeProbeD cmd) => Record(cmd.Key, cmd.Index, cmd.Id);

    /// <summary>The send index whose handler never returns: the test stops its host while the call runs (a crash after Started).</summary>
    public const int Hangs = -1;

    private async Task Record(string key, int index, Guid commandId)
    {
        GuaranteeProbeLog.Write(key, new GuaranteeInvocation(index, commandId, destination.Name));
        if (index == Hangs) await Task.Delay(TimeSpan.FromMinutes(2));
    }
}

/// <summary>The destination (application) name a probe handler host runs as; registered by the test host.</summary>
public sealed record GuaranteeProbeDestination(string Name);
