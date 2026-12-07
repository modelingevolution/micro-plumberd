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
/// A named queue keeps the SEND order ACROSS command types: one handler with four command types, commands of all four sent in a known order on ONE
/// named queue (each send awaiting its append), then the handler service restarted and more sent. Handled order must equal send order for every
/// command handled. As on a store used before: the store already holds commands of these types (planted history) and the handler service's
/// app command stream is new, so the service's source catches up while the test's commands arrive (on 1.4.0 its join projection over one
/// $et stream per type interleaves by type then). The store: the one named by MP_TEST_STORE (a connection string), else a KurrentDB this test
/// starts in Docker.
/// </summary>
public class NamedQueueOrderAcrossTypesIntegrationTests(EventStoreServer eventStore, ITestOutputHelper output)
    : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private static readonly string? External = Environment.GetEnvironmentVariable("MP_TEST_STORE");
    private KurrentDBClientSettings Settings => External is { } c ? KurrentDBClientSettings.Create(c) : eventStore.GetEventStoreSettings();

    private readonly string _appStream = $">mp-test-queue-order-{Guid.NewGuid():N}";

    private async Task<TestAppHost> StartServerAsync()
    {
        var server = new TestAppHost(output);
        // Look-back zero: the restart starts at the end as 1.4.0 did, so this test sees order only. Replaying the look-back at a restart
        // (requirement 5l, 2) runs commands again by design; CommandLookBackIntegrationTests covers it.
        server.Configure(x => x.AddPlumberd(Settings, (sp, c) =>
            {
                c.Conventions.ServicesConventions().AppCommandStreamConvention = () => _appStream;
                c.ServicesConfig().CommandLookBack = TimeSpan.Zero;
            })
            .AddCommandHandler<OrderedKindsCommandHandler>());
        await server.StartAsync();
        await server.Host.Services.GetRequiredService<ICommandHandlerReadiness>().WhenSubscribed.WaitAsync(TimeSpan.FromSeconds(60));
        return server;
    }

    private static object Kind(int i) => (i % 4) switch
    {
        0 => new OrderedKindA { Index = i }, 1 => new OrderedKindB { Index = i }, 2 => new OrderedKindC { Index = i }, _ => new OrderedKindD { Index = i },
    };

    private static async Task SendAsync(ICommandBus bus, string key, CommandQueue queue, int from, int count)
    {
        for (var i = from; i < from + count; i++) await bus.SendAsync(key, Kind(i), queue, fireAndForget: true);
    }

    private static async Task WaitForAsync(string key, IEnumerable<int> indices, TimeSpan within)
    {
        var want = indices.ToHashSet();
        var until = DateTime.UtcNow + within;
        while (DateTime.UtcNow < until && !want.IsSubsetOf(OrderedKindsLog.Read(key))) await Task.Delay(50);
    }

    /// <summary>History: <paramref name="perType"/> commands of each of the four types for ANOTHER recipient, in a stream of their own, appended
    /// before the handler service starts (what earlier runs leave in a store). No session: nobody waits for them.</summary>
    private async Task PlantHistoryAsync(int perType)
    {
        await using var client = new KurrentDBClient(Settings);
        var other = Guid.NewGuid().ToString("N");
        var events = Enumerable.Range(0, perType * 4).Select(i =>
        {
            var type = (i % 4) switch { 0 => nameof(OrderedKindA), 1 => nameof(OrderedKindB), 2 => nameof(OrderedKindC), _ => nameof(OrderedKindD) };
            var data = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { Id = Guid.NewGuid(), Index = -1 });
            var meta = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { RecipientId = other, SessionId = Guid.Empty });
            return new EventData(Uuid.NewUuid(), type, data, meta);
        }).ToList();
        foreach (var chunk in events.Chunk(500))
            await client.AppendToStreamAsync($"mp-test-history-{other}", StreamState.Any, chunk);
    }

    /// <summary>PR 69's scenario, split in three named tests by requirement 5b; the steps are PR 69's, unchanged.</summary>
    private async Task<int[]> RunPr69ScenarioAsync(string key, int plantedPerType)
    {
        CommandQueue queue = $"test/{key}";
        using var client = new TestAppHost(output);
        var bus = (await client.Configure(x => x.AddPlumberd(Settings, (sp, c) => c.ServicesConfig().DefaultTimeout = TimeSpan.FromSeconds(30))).StartAsync())
            .GetRequiredService<ICommandBus>();

        if (plantedPerType > 0) await PlantHistoryAsync(plantedPerType);
        var server = await StartServerAsync();
        await SendAsync(bus, key, queue, 0, 60);
        await WaitForAsync(key, Enumerable.Range(0, 60), TimeSpan.FromSeconds(60));
        await server.Host.StopAsync();
        server.Dispose();

        await SendAsync(bus, key, queue, 60, 20);   // while no handler service runs
        server = await StartServerAsync();
        await SendAsync(bus, key, queue, 80, 20);
        await WaitForAsync(key, Enumerable.Range(80, 20), TimeSpan.FromSeconds(60));
        await Task.Delay(2000);
        await server.Host.StopAsync();
        server.Dispose();

        var handled = OrderedKindsLog.Read(key);
        output.WriteLine($"handled {handled.Length}: {string.Join(",", handled)}");
        handled.Should().Contain(Enumerable.Range(0, 60), "every command sent while the handler ran was handled").And.Contain(Enumerable.Range(80, 20));
        return handled;
    }

    [Fact]
    public async Task Four_command_types_on_one_named_queue_are_handled_in_send_order_across_types_and_across_a_restart()
    {
        var handled = await RunPr69ScenarioAsync(Guid.NewGuid().ToString("N"), plantedPerType: 0);
        handled.Should().BeInAscendingOrder("a named queue keeps the send order across command types");
    }

    [Fact]
    public async Task On_a_store_that_already_holds_history_the_send_order_across_types_is_kept()
    {
        var handled = await RunPr69ScenarioAsync(Guid.NewGuid().ToString("N"), plantedPerType: 1000);
        handled.Should().BeInAscendingOrder("a named queue keeps the send order across command types, also on a used store");
    }

    [Fact]
    public async Task Each_command_of_the_named_queue_is_handled_once()
    {
        var handled = await RunPr69ScenarioAsync(Guid.NewGuid().ToString("N"), plantedPerType: 1000);
        handled.Should().OnlyHaveUniqueItems("each command is handled once: no second delivery, also not by the service that was stopped");
    }

    [Fact]
    public async Task Index_start_disables_the_legacy_command_join_and_preserves_queue_order()
    {
        await using var store = new KurrentDBClient(Settings);
        await using var projections = new KurrentDBProjectionManagementClient(Settings);
        var commandTypes = new[] { nameof(OrderedKindA), nameof(OrderedKindB), nameof(OrderedKindC), nameof(OrderedKindD) };
        (await projections.TryCreateJoinProjection(store, _appStream, commandTypes)).Should().BeTrue();
        await WaitForProjectionStatusAsync(projections, "Running");

        using var server = await StartServerAsync();
        await WaitForProjectionStatusAsync(projections, "Stopped");

        using var sender = new TestAppHost(output);
        var bus = (await sender.Configure(x => x.AddPlumberd(Settings)).StartAsync()).GetRequiredService<ICommandBus>();
        var key = Guid.NewGuid().ToString("N");
        CommandQueue queue = $"test/{key}";
        await SendAsync(bus, key, queue, 0, 40);
        var expected = Enumerable.Range(0, 40);
        await WaitForAsync(key, expected, TimeSpan.FromSeconds(30));

        OrderedKindsLog.Read(key).Should().Equal(expected);
        await server.Host.StopAsync();
    }

    private async Task WaitForProjectionStatusAsync(KurrentDBProjectionManagementClient projections, string expected)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        string? status;
        do
        {
            status = (await projections.GetStatusAsync(_appStream))?.Status;
            if (status == expected) return;
            await Task.Delay(100);
        } while (DateTime.UtcNow < until);

        status.Should().Be(expected, "the store reports the command join's status");
    }

    public async Task InitializeAsync() { if (External is null) await eventStore.StartInDocker(); }

    public async Task DisposeAsync() => await eventStore.DisposeAsync();
}
