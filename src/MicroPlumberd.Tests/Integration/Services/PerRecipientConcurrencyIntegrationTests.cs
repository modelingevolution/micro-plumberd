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
/// <c>[CommandHandler(Concurrency = Concurrency.PerRecipient)]</c> through a real store: sender session → store → handler
/// service → handler. The handlers are registered with the product's own <c>AddCommandHandler</c>.
/// </summary>
public class PerRecipientConcurrencyIntegrationTests(EventStoreServer eventStore, ITestOutputHelper output)
    : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly TestAppHost _server = new(output);
    private readonly TestAppHost _client = new(output);
    private readonly string _log = Guid.NewGuid().ToString("N");

    private async Task<ICommandBus> StartAsync()
    {
        _server.Configure(x => x
            .AddPlumberd(eventStore.GetEventStoreSettings())
            .AddCommandHandler<RecipientWorkCommandHandler>(start: StreamPosition.Start)
            .AddCommandHandler<OtherRecipientWorkCommandHandler>(start: StreamPosition.Start)
            .AddCommandHandler<ParallelWorkCommandHandler>(start: StreamPosition.Start));
        await _server.StartAsync();

        var client = await _client.Configure(x => x
                .AddPlumberd(eventStore.GetEventStoreSettings(), (sp, c) => c.ServicesConfig().DefaultTimeout = TimeSpan.FromSeconds(30)))
            .StartAsync();
        return client.GetRequiredService<ICommandBus>();
    }

    private static string Recipient() => Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Commands_to_one_recipient_run_one_after_another_in_store_order()
    {
        var bus = await StartAsync();
        var recipient = Recipient();

        // The slow one first, all appended without waiting: unordered, the fast ones would overtake it.
        await bus.SendAsync(recipient, new RecipientWork { Log = _log, Label = "a", DelayMs = 600 }, fireAndForget: true);
        await bus.SendAsync(recipient, new RecipientWork { Log = _log, Label = "b", DelayMs = 100 }, fireAndForget: true);
        await bus.SendAsync(recipient, new RecipientWork { Log = _log, Label = "c" });

        QueuedWorkLog.Read(_log).Should().Equal("a start", "a end", "b start", "b end", "c start", "c end");
    }

    [Fact]
    public async Task Commands_to_one_recipient_of_two_PerRecipient_handler_classes_share_the_recipients_queue()
    {
        var bus = await StartAsync();
        var recipient = Recipient();

        await bus.SendAsync(recipient, new RecipientWork { Log = _log, Label = "a", DelayMs = 600 }, fireAndForget: true);
        await bus.SendAsync(recipient, new OtherRecipientWork { Log = _log, Label = "b", DelayMs = 100 }, fireAndForget: true);
        await bus.SendAsync(recipient, new RecipientWork { Log = _log, Label = "c" });

        QueuedWorkLog.Read(_log).Should().Equal("a start", "a end", "b start", "b end", "c start", "c end");
    }

    [Fact]
    public async Task Commands_to_two_recipients_run_side_by_side()
    {
        var bus = await StartAsync();

        await bus.SendAsync(Recipient(), new RecipientWork { Log = _log, Label = "slow", DelayMs = 1500 }, fireAndForget: true);
        await bus.SendAsync(Recipient(), new OtherRecipientWork { Log = _log, Label = "fast" });

        QueuedWorkLog.Read(_log).Should().Contain("fast end").And.NotContain("slow end");
    }

    [Fact]
    public async Task A_Parallel_handler_runs_commands_to_one_recipient_side_by_side()
    {
        var bus = await StartAsync();
        var recipient = Recipient();

        await bus.SendAsync(recipient, new ParallelWork { Log = _log, Label = "slow", DelayMs = 1500 }, fireAndForget: true);
        await bus.SendAsync(recipient, new ParallelWork { Log = _log, Label = "fast" });

        QueuedWorkLog.Read(_log).Should().Contain("fast end").And.NotContain("slow end");
    }

    [Fact]
    public async Task The_senders_named_queue_wins_over_the_recipients_queue()
    {
        var bus = await StartAsync();
        var recipient = Recipient();

        // The slow one runs in the named queue, the fast one in the recipient's: two queues, so they overlap.
        await bus.SendAsync(recipient, new RecipientWork { Log = _log, Label = "slow", DelayMs = 1500 }, $"test/{_log}", fireAndForget: true);
        await bus.SendAsync(recipient, new RecipientWork { Log = _log, Label = "fast" });

        QueuedWorkLog.Read(_log).Should().Contain("fast end").And.NotContain("slow end");
    }

    [Fact]
    public async Task A_PerRecipient_handler_that_waits_for_a_command_to_its_own_recipient_is_refused_instead_of_hanging()
    {
        var bus = await StartAsync();

        await bus.SendAsync(Recipient(), new RecipientWork { Log = _log, Label = "outer", ThenSendToSelfAndWait = true });

        QueuedWorkLog.Read(_log).Should().Equal("outer start", "outer refused", "outer end");
    }

    [Fact]
    public async Task A_PerRecipient_handler_that_sends_to_its_own_recipient_fire_and_forget_runs_it_next()
    {
        var bus = await StartAsync();

        await bus.SendAsync(Recipient(), new RecipientWork { Log = _log, Label = "outer", DelayMs = 300, ThenSendToSelfFireAndForget = true });
        await WaitUntilLogged("outer-inner end");

        QueuedWorkLog.Read(_log).Should().Equal("outer start", "outer end", "outer-inner start", "outer-inner end");
    }

    private async Task WaitUntilLogged(string line)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!QueuedWorkLog.Read(_log).Contains(line) && DateTime.UtcNow < until)
            await Task.Delay(50);
    }

    public async Task InitializeAsync() => await eventStore.StartInDocker();

    public async Task DisposeAsync()
    {
        _client.Dispose();
        _server.Dispose();
        await eventStore.DisposeAsync();
    }
}
