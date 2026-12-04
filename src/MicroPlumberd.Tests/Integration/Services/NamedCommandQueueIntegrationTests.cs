using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.Services;

/// <summary>Named command queues through a real store: sender session → store → handler service → handler.</summary>
public class NamedCommandQueueIntegrationTests(EventStoreServer eventStore, ITestOutputHelper output)
    : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly TestAppHost _server = new(output);
    private readonly TestAppHost _client = new(output);

    private async Task<ICommandBus> StartAsync()
    {
        _server.Configure(x => x
            .AddPlumberd(eventStore.GetEventStoreSettings())
            .AddCommandHandler<QueuedWorkCommandHandler>(start: StreamPosition.Start));
        await _server.StartAsync();

        var client = await _client.Configure(x => x
                .AddPlumberd(eventStore.GetEventStoreSettings(), (sp, c) => c.ServicesConfig().DefaultTimeout = TimeSpan.FromSeconds(30)))
            .StartAsync();
        return client.GetRequiredService<ICommandBus>();
    }

    [Fact]
    public async Task Commands_of_one_named_queue_are_executed_one_after_another_in_the_order_sent()
    {
        var bus = await StartAsync();
        var key = Guid.NewGuid().ToString("N");
        CommandQueue queue = $"test/{key}";

        // The slow one first, all appended without waiting: unordered, the fast ones would overtake it.
        await bus.SendAsync(key, new QueuedWork { Label = "a", DelayMs = 600 }, queue, fireAndForget: true);
        await bus.SendAsync(key, new QueuedWork { Label = "b", DelayMs = 100 }, queue, fireAndForget: true);
        await bus.SendAsync(key, new QueuedWork { Label = "c" }, queue);   // waits: it is the last of the queue

        QueuedWorkLog.Read(key).Should().Equal("a start", "a end", "b start", "b end", "c start", "c end");
    }

    [Fact]
    public async Task Without_a_queue_commands_still_run_side_by_side()
    {
        var bus = await StartAsync();
        var key = Guid.NewGuid().ToString("N");

        await bus.SendAsync(key, new QueuedWork { Label = "slow", DelayMs = 1500 }, fireAndForget: true);
        await bus.SendAsync(key, new QueuedWork { Label = "fast" });

        // The fast one ended while the slow one was still running: nobody put them in a queue.
        QueuedWorkLog.Read(key).Should().Contain("fast end").And.NotContain("slow end");
    }

    [Fact]
    public async Task Two_queues_do_not_wait_for_each_other()
    {
        var bus = await StartAsync();
        var key = Guid.NewGuid().ToString("N");

        await bus.SendAsync(key, new QueuedWork { Label = "slow", DelayMs = 1500 }, $"test/{key}/1", fireAndForget: true);
        await bus.SendAsync(key, new QueuedWork { Label = "fast" }, $"test/{key}/2");

        QueuedWorkLog.Read(key).Should().Contain("fast end").And.NotContain("slow end");
    }

    [Fact]
    public async Task A_handler_that_waits_for_its_own_queue_is_refused_instead_of_hanging()
    {
        var bus = await StartAsync();
        var key = Guid.NewGuid().ToString("N");
        var queue = $"test/{key}";

        await bus.SendAsync(key, new QueuedWork { Label = "outer", ThenSendAndWaitOnQueue = queue }, queue);

        QueuedWorkLog.Read(key).Should().Equal("outer start", "outer refused", "outer end");
    }

    public async Task InitializeAsync() => await eventStore.StartInDocker();

    public async Task DisposeAsync()
    {
        _client.Dispose();
        _server.Dispose();
        await eventStore.DisposeAsync();
    }
}
