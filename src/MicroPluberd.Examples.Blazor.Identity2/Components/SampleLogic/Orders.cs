using System.Collections.Concurrent;
using MicroPlumberd;
using MicroPlumberd.Services;

namespace MicroPluberd.Examples.Blazor.Identity2.Components.SampleLogic;

// Sample commands and a read model so the permission tree (epic 169) has a Sales > Orders group to show.

/// <summary>Places an order for a customer.</summary>
public record PlaceOrder
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string? Customer { get; init; }
}

/// <summary>Cancels an order.</summary>
public record CancelOrder
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

[OutputStream("Order")]
public record OrderPlaced
{
    public string? Customer { get; init; }
}

[OutputStream("Order")]
public record OrderCancelled;

[CommandHandler]
public partial class OrderCommandHandler(IPlumberInstance plumber)
{
    public async Task Handle(Guid id, PlaceOrder cmd) => await plumber.AppendEvent(new OrderPlaced { Customer = cmd.Customer }, id);

    public async Task Handle(Guid id, CancelOrder cmd) => await plumber.AppendEvent(new OrderCancelled(), id);
}

/// <summary>The open orders with their customers.</summary>
[EventHandler]
public partial class OrdersModel
{
    private readonly ConcurrentDictionary<Guid, string?> _customerByOrder = new();

    public IReadOnlyDictionary<Guid, string?> Open => _customerByOrder;

    private Task Given(Metadata m, OrderPlaced ev)
    {
        _customerByOrder[m.StreamId<Guid>()] = ev.Customer;
        return Task.CompletedTask;
    }

    private Task Given(Metadata m, OrderCancelled ev)
    {
        _customerByOrder.TryRemove(m.StreamId<Guid>(), out _);
        return Task.CompletedTask;
    }
}
