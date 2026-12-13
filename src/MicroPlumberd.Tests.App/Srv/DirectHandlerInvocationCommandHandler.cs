using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.App.Srv;

/// <summary>Executed by a direct handler invocation. Its handler logs "<see cref="Label"/> start", passes the gate armed for it, and logs "<see cref="Label"/> end".</summary>
[DirectHandlerInvocation]
public record DirectWork
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Label { get; init; } = "";
}

/// <summary>A stop: executed by a direct handler invocation, it logs "stop".</summary>
[DirectHandlerInvocation]
public record DirectStop
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>Executed by a direct handler invocation. Its handler logs "fail" and throws <see cref="FaultException{WorkFault}"/> with <see cref="Reason"/>.</summary>
[DirectHandlerInvocation]
public record FailingDirectWork
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Reason { get; init; } = "";
}

/// <summary>
/// Executed by a direct handler invocation. Its handler logs <see cref="Label"/>. <see cref="Label"/> is checked by both
/// validators (a [Required] property); <see cref="Count"/> only by the bus's, which validates all properties.
/// </summary>
[DirectHandlerInvocation]
public record ValidatedDirectWork
{
    public Guid Id { get; init; } = Guid.NewGuid();
    [Required] public string? Label { get; init; }
    [Range(1, 10)] public int Count { get; init; } = 1;
}

/// <summary>Goes through the event store. Its handler logs "<see cref="Label"/> start", passes the gate armed for it, and logs "<see cref="Label"/> end".</summary>
public record StoreWork
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Label { get; init; } = "";
}

/// <summary>The data of the fault <see cref="FailingDirectWork"/> throws.</summary>
public record WorkFault(string Reason);

/// <summary>One thing a handler did, and which handler instance did it.</summary>
public readonly record struct HandlerStep(string What, Guid Handler);

/// <summary>What the handlers of one test did, in order. Keyed by the test's own recipient id so parallel tests do not mix.</summary>
public static class HandlerStepLog
{
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<HandlerStep>> Logs = new();
    public static void Write(string key, HandlerStep step) => Logs.GetOrAdd(key, _ => new()).Enqueue(step);
    public static HandlerStep[] Read(string key) => Logs.TryGetValue(key, out var q) ? q.ToArray() : [];
    public static string[] ReadWhat(string key) => Read(key).Select(x => x.What).ToArray();
}

/// <summary>
/// Holds a handler inside its work until the test opens the gate: the test arms a gate for a recipient id and a label, the
/// handler of that label signals <see cref="Entered"/> and waits for <see cref="Open"/>. A label without a gate passes at once.
/// </summary>
public sealed class HandlerGate
{
    private static readonly ConcurrentDictionary<(string Key, string Label), HandlerGate> Gates = new();
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static HandlerGate Arm(string key, string label) => Gates[(key, label)] = new HandlerGate();

    public static Task PassAsync(string key, string label)
    {
        if (!Gates.TryGetValue((key, label), out var gate)) return Task.CompletedTask;
        gate._entered.SetResult();
        return gate._opened.Task;
    }

    /// <summary>Completes when the handler has reached the gate.</summary>
    public Task Entered => _entered.Task;

    /// <summary>Lets the handler continue.</summary>
    public void Open() => _opened.SetResult();
}

/// <summary>One handler for direct and store-path commands. Every step it logs carries its instance, and so does its disposal.</summary>
[CommandHandler]
public partial class DirectHandlerInvocationCommandHandler : IDisposable
{
    private readonly Guid _instance = Guid.NewGuid();
    private string? _lastKey;

    public Task Handle(string id, DirectWork cmd) => Work(id, cmd.Label);

    public Task Handle(string id, StoreWork cmd) => Work(id, cmd.Label);

    public Task Handle(string id, DirectStop cmd)
    {
        Log(id, "stop");
        return Task.CompletedTask;
    }

    public Task Handle(string id, ValidatedDirectWork cmd) => Work(id, cmd.Label!);

    [ThrowsFaultException<WorkFault>]
    public Task Handle(string id, FailingDirectWork cmd)
    {
        Log(id, "fail");
        throw new FaultException<WorkFault>(new WorkFault(cmd.Reason));
    }

    public void Dispose()
    {
        if (_lastKey is not null) Log(_lastKey, "disposed");
    }

    private async Task Work(string id, string label)
    {
        Log(id, $"{label} start");
        await HandlerGate.PassAsync(id, label);
        Log(id, $"{label} end");
    }

    private void Log(string id, string what)
    {
        _lastKey = id;
        HandlerStepLog.Write(id, new HandlerStep(what, _instance));
    }
}
