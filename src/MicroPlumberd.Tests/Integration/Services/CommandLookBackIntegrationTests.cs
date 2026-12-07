using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.Services;

/// <summary>
/// Requirement 5l (2): a handler that starts handles the commands written in the last N seconds before it subscribed (N configurable,
/// default 30; 0 = the end). Each test sends a command that must NOT run and one that MUST, so neither passes on a handler that
/// receives nothing, nor on one that receives everything.
/// </summary>
[Trait("Category", "Integration")]
public class CommandLookBackIntegrationTests(EventStoreServer eventStore, ITestOutputHelper output) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly List<TestAppHost> _hosts = new();

    private async Task<ICommandBus> StartSenderAsync()
    {
        var host = new TestAppHost(output);
        _hosts.Add(host);
        return (await host.Configure(x => x.AddPlumberd(eventStore.GetEventStoreSettings())).StartAsync()).GetRequiredService<ICommandBus>();
    }

    private async Task StartHandlerAsync(Action<IServicesConfig>? configure = null, KurrentDBClientSettings? settings = null)
    {
        var host = new TestAppHost(output);
        _hosts.Add(host);
        var destination = $">lookback-{Guid.NewGuid():N}";
        host.Configure(x => x.AddPlumberd(settings ?? eventStore.GetEventStoreSettings(), (_, c) =>
            {
                c.Conventions.ServicesConventions().AppCommandStreamConvention = () => destination;
                configure?.Invoke(c.ServicesConfig());
            })
            .AddCommandHandler<OrderedKindsCommandHandler>());
        await host.StartAsync();
        await host.Host.Services.GetRequiredService<ICommandHandlerReadiness>().WhenSubscribed.WaitAsync(TimeSpan.FromSeconds(60));
    }

    private static async Task<int[]> HandledAsync(string key, int expected)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < until && OrderedKindsLog.Read(key).Length < expected) await Task.Delay(100);
        await Task.Delay(TimeSpan.FromSeconds(2));   // anything that would run late, runs now
        return OrderedKindsLog.Read(key);
    }

    [Fact]
    public async Task A_command_written_5_seconds_before_the_handler_subscribed_is_handled_and_one_written_60_seconds_before_is_not()
    {
        var key = Guid.NewGuid().ToString("N");
        var bus = await StartSenderAsync();
        await bus.SendAsync(key, new OrderedKindA { Index = 60 }, fireAndForget: true);
        await Task.Delay(TimeSpan.FromSeconds(55));
        await bus.SendAsync(key, new OrderedKindB { Index = 5 }, fireAndForget: true);
        await Task.Delay(TimeSpan.FromSeconds(5));

        await StartHandlerAsync();   // default look-back: 30 s

        (await HandledAsync(key, 1)).Should().Equal([5], "written 5 s before: handled; written 60 s before: not");
    }

    [Fact]
    public async Task With_a_look_back_of_zero_the_handler_starts_at_the_end()
    {
        var key = Guid.NewGuid().ToString("N");
        var bus = await StartSenderAsync();
        await bus.SendAsync(key, new OrderedKindA { Index = 0 }, fireAndForget: true);
        await Task.Delay(TimeSpan.FromSeconds(1));

        await StartHandlerAsync(c => c.CommandLookBack = TimeSpan.Zero);
        await bus.SendAsync(key, new OrderedKindB { Index = 1 }, fireAndForget: true);

        (await HandledAsync(key, 1)).Should().Equal([1], "written before the start: not handled; written after: handled");
    }

    [Fact]
    public async Task With_a_look_back_of_zero_a_command_written_while_the_subscription_is_down_before_its_first_delivery_is_handled()
    {
        var key = Guid.NewGuid().ToString("N");
        var bus = await StartSenderAsync();
        await using var link = new TcpLink(eventStore.HttpPort);   // the handler reaches the store only through this link
        await StartHandlerAsync(c => c.CommandLookBack = TimeSpan.Zero,
            KurrentDBClientSettings.Create(new UriBuilder(eventStore.HttpUrl) { Port = link.Port }.Uri.ToString()));

        link.Cut();   // the subscription drops before it delivered anything; the store runs on
        await bus.SendAsync(key, new OrderedKindA { Index = 1 }, fireAndForget: true);
        link.Restore();

        (await HandledAsync(key, 1)).Should().Equal([1], "a command written while the subscription was down is handled after it reconnects");
    }

    public async Task InitializeAsync() => await eventStore.StartInDocker();

    public async Task DisposeAsync()
    {
        foreach (var host in _hosts)
        {
            if (host.Host is not null) await host.Host.StopAsync(TimeSpan.FromSeconds(10));
            host.Dispose();
        }
        await eventStore.DisposeAsync();
    }
}
