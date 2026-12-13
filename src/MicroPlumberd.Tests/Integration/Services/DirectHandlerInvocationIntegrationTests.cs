using System.Text;
using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.Services;

/// <summary>
/// feature-004 design.md § Tests, on a real store: one application hosts the handler and sends to it, as an application whose
/// screen drives its own handler does. A <see cref="DirectHandlerInvocationAttribute"/> command is executed inside the send;
/// a command without it goes through the store to the same handler.
/// </summary>
public class DirectHandlerInvocationIntegrationTests(EventStoreServer eventStore, ITestOutputHelper output)
    : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private readonly TestAppHost _app = new(output);

    private async Task<IServiceProvider> StartAsync()
    {
        var services = await _app.Configure(x => x
                .AddPlumberd(eventStore.GetEventStoreSettings(), (_, c) => c.ServicesConfig().DefaultTimeout = Limit)
                .AddCommandHandler<DirectHandlerInvocationCommandHandler>(start: StreamPosition.Start))
            .StartAsync();
        await services.GetRequiredService<ICommandHandlerReadiness>().WhenSubscribed.WaitAsync(Limit);
        return services;
    }

    [Fact]
    public async Task A_direct_stop_completes_while_a_store_path_command_of_the_same_handler_runs_in_a_named_queue()
    {
        var services = await StartAsync();
        var bus = services.GetRequiredService<ICommandBus>();
        var key = Guid.NewGuid().ToString("N");
        var gate = HandlerGate.Arm(key, "long");
        var longWork = new StoreWork { Label = "long" };
        var stop = new DirectStop();

        var work = bus.SendAsync(key, longWork, $"test/{key}");
        await gate.Entered.WaitAsync(Limit);
        await bus.SendAsync(key, stop).WaitAsync(Limit);

        work.IsCompleted.Should().BeFalse();
        HandlerStepLog.ReadWhat(key).Should().Equal("long start", "stop", "disposed");
        gate.Open();
        await work.WaitAsync(Limit);

        var client = services.GetRequiredService<IPlumberInstance>().Client;
        (await EventsMentioning(client, longWork.Id, nameof(StoreWork))).Should().Equal(nameof(StoreWork), $"{nameof(StoreWork)}Executed");
        (await EventsMentioning(client, stop.Id, nameof(DirectStop))).Should().BeEmpty();
    }

    [Fact]
    public async Task After_a_direct_send_the_store_holds_no_command_and_no_answer_for_it()
    {
        var services = await StartAsync();
        var bus = services.GetRequiredService<ICommandBus>();
        var key = Guid.NewGuid().ToString("N");
        var direct = new DirectWork { Label = "direct" };
        var control = new StoreWork { Label = "control" };

        await bus.SendAsync(key, direct);
        await bus.SendAsync(key, control);   // the planted positive: a store-path command and its answer ARE found

        var client = services.GetRequiredService<IPlumberInstance>().Client;
        (await EventsMentioning(client, control.Id, nameof(StoreWork))).Should().Equal(nameof(StoreWork), $"{nameof(StoreWork)}Executed");
        (await EventsMentioning(client, direct.Id, nameof(DirectWork))).Should().BeEmpty();
    }

    /// <summary>The types of the events whose type starts with <paramref name="typePrefix"/> and whose data carries <paramref name="id"/>.</summary>
    private static async Task<string[]> EventsMentioning(KurrentDBClient client, Guid id, string typePrefix)
    {
        var found = new List<string>();
        await foreach (var e in client.ReadAllAsync(Direction.Forwards, Position.Start, EventTypeFilter.Prefix(typePrefix)))
            if (Encoding.UTF8.GetString(e.Event.Data.Span).Contains(id.ToString(), StringComparison.OrdinalIgnoreCase))
                found.Add(e.Event.EventType);
        return found.ToArray();
    }

    public async Task InitializeAsync() => await eventStore.StartInDocker();

    public async Task DisposeAsync()
    {
        _app.Dispose();
        await eventStore.DisposeAsync();
    }
}
