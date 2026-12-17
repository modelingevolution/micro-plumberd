using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.App.Srv;

/// <summary>Executed by a direct handler invocation; its handler logs the operation context it runs in.</summary>
[DirectHandlerInvocation]
public record DirectContextProbe
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>A direct command whose Id is not a Guid.</summary>
[DirectHandlerInvocation]
public record DirectIntIdWork(int Id);

/// <summary>A direct command with no Id at all.</summary>
[DirectHandlerInvocation]
public record DirectNoIdWork
{
    public string Label { get; init; } = "";
}

/// <summary>Logs, per recipient, the flow, correlation and causation it sees, and that the id-less commands ran.</summary>
[CommandHandler]
public partial class DirectContextProbeHandler
{
    public Task Handle(string id, DirectContextProbe cmd)
    {
        var context = OperationContext.Current;
        HandlerStepLog.Write(id, new HandlerStep($"flow {context?.Flow.ToString() ?? "none"}", Guid.Empty));
        HandlerStepLog.Write(id, new HandlerStep($"correlation {(context?.GetCorrelationId() is { } c ? (c == cmd.Id ? "own" : "other") : "none")}", Guid.Empty));
        HandlerStepLog.Write(id, new HandlerStep($"causation {(context?.GetCausationId() is { } k ? (k == cmd.Id ? "own" : "other") : "none")}", Guid.Empty));
        return Task.CompletedTask;
    }

    public Task Handle(string id, DirectIntIdWork cmd)
    {
        HandlerStepLog.Write(id, new HandlerStep("int id ran", Guid.Empty));
        return Task.CompletedTask;
    }

    public Task Handle(string id, DirectNoIdWork cmd)
    {
        HandlerStepLog.Write(id, new HandlerStep("no id ran", Guid.Empty));
        return Task.CompletedTask;
    }
}
