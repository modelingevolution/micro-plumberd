using MicroPlumberd.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Tests.App.Srv;

/// <summary>Sent from a door; its handler sends <see cref="HopTwo"/>.</summary>
public record HopOne { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Sent by the handler of <see cref="HopOne"/>; its handler sends <see cref="HopThree"/>.</summary>
public record HopTwo { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>The third level of the store-path chain.</summary>
public record HopThree { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Sent from a door, handled in the sender's call; its handler sends <see cref="HopDirectTwo"/>.</summary>
[DirectHandlerInvocation]
public record HopDirectOne { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Sent by the handler of <see cref="HopDirectOne"/>; its handler sends <see cref="HopDirectThree"/>.</summary>
[DirectHandlerInvocation]
public record HopDirectTwo { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>The third level of the direct-path chain.</summary>
[DirectHandlerInvocation]
public record HopDirectThree { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Sent from a door, handled in the sender's call; its handler sends <see cref="HopThree"/> from a scope it opens.</summary>
[DirectHandlerInvocation]
public record HopFromChildScope { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Sent from a door; its handler appends <see cref="HopPinged"/>, which <see cref="HopProcessor"/> reacts to.</summary>
public record HopPing { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Sent by <see cref="HopProcessor"/>.</summary>
public record HopProcessed { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>The event a door command leaves; <see cref="Key"/> is the recipient the steps are logged under.</summary>
[OutputStream("HopPinged")]
public record HopPinged { public string Key { get; init; } = ""; }

/// <summary>Each handler logs its command and the hop it was handled at, then sends the next level.</summary>
[CommandHandler]
public partial class HopChainHandler(ICommandBus bus, IPlumber plumber, IServiceScopeFactory scopes)
{
    public async Task Handle(string id, HopFromChildScope cmd)
    {
        await using var child = scopes.CreateAsyncScope();
        await child.ServiceProvider.GetRequiredService<ICommandBus>().SendAsync(id, new HopThree());
    }

    public async Task Handle(string id, HopOne cmd) { Log(id, "one"); await bus.SendAsync(id, new HopTwo()); }
    public async Task Handle(string id, HopTwo cmd) { Log(id, "two"); await bus.SendAsync(id, new HopThree()); }
    public Task Handle(string id, HopThree cmd) { Log(id, "three"); return Task.CompletedTask; }

    public async Task Handle(string id, HopDirectOne cmd) { Log(id, "one"); await bus.SendAsync(id, new HopDirectTwo()); }
    public async Task Handle(string id, HopDirectTwo cmd) { Log(id, "two"); await bus.SendAsync(id, new HopDirectThree()); }
    public Task Handle(string id, HopDirectThree cmd) { Log(id, "three"); return Task.CompletedTask; }

    public Task Handle(string id, HopPing cmd) => plumber.AppendEvent(new HopPinged { Key = id }, Guid.Parse(id));
    public Task Handle(string id, HopProcessed cmd) { Log(id, "processed"); return Task.CompletedTask; }

    private static void Log(string id, string what) =>
        HandlerStepLog.Write(id, new HandlerStep($"{what}:{OperationContext.Current?.GetHop()}", Guid.Empty));
}

/// <summary>A scoped processor: it reacts to <see cref="HopPinged"/> by sending <see cref="HopProcessed"/> on its scope's bus,
/// to the recipient <c>{key}/scoped</c>.</summary>
[EventHandler]
public partial class HopScopedProcessor(ICommandBus bus)
{
    private Task Given(Metadata m, HopPinged ev) => bus.SendAsync($"{ev.Key}/scoped", new HopProcessed());
}

/// <summary>A processor: it reacts to <see cref="HopPinged"/> by sending <see cref="HopProcessed"/> through a rented bus.</summary>
[EventHandler]
public partial class HopProcessor(ICommandBusPool pool)
{
    private async Task Given(Metadata m, HopPinged ev)
    {
        using var bus = await pool.RentScope();
        await bus.SendAsync(ev.Key, new HopProcessed());
    }
}
