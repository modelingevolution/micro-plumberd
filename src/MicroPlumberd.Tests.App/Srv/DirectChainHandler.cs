using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.App.Srv;

/// <summary>Executed by a direct handler invocation; its handler sends <see cref="DirectChainInner"/>, also direct.</summary>
[DirectHandlerInvocation]
public record DirectChainOuter
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>Executed by a direct handler invocation; its handler logs "inner".</summary>
[DirectHandlerInvocation]
public record DirectChainInner
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>Executed by a direct handler invocation; its handler sends a direct command with an int id and one with no id.</summary>
[DirectHandlerInvocation]
public record DirectIdlessChain
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

/// <summary>A direct command whose handler sends a second direct command, as a handler on the store path does.</summary>
[CommandHandler]
public partial class DirectChainHandler(ICommandBus bus)
{
    public Task Handle(string id, DirectChainOuter cmd) => bus.SendAsync(id, new DirectChainInner());

    public async Task Handle(string id, DirectIdlessChain cmd)
    {
        await bus.SendAsync(id, new DirectIntIdWork(5));
        await bus.SendAsync(id, new DirectNoIdWork { Label = "x" });
    }

    public Task Handle(string id, DirectChainInner cmd)
    {
        HandlerStepLog.Write(id, new HandlerStep("inner", Guid.Empty));
        return Task.CompletedTask;
    }
}
