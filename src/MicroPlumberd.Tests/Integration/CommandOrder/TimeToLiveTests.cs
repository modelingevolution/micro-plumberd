using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.CommandOrder;

/// <summary>
/// Requirements 5d and 5i: ONE configured time to live, default 30 seconds. At start the handler looks back over it and no further: a
/// command sent while its handler was down runs if it is younger than that at start, and is skipped if it is older, however it was sent
/// (SendAsync or QueueAsync, 5h). It closes the start race: a command sent just before the handler subscribed is handled (5d).
/// Results rows T1 and T2 measured the store behaviour these tests rely on.
/// </summary>
[Trait("Category", "Integration")]
public class TimeToLiveTests(EventStoreServer store, ITestOutputHelper output) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly GuaranteeHarness _h = new(store, output);
    private static string NewKey() => Guid.NewGuid().ToString("N");

    private async Task SendWhileNoHandlerRunsAsync(string key, int index)
    {
        var sender = await _h.StartSenderAsync();
        using var bus = await sender.RentScope();
        await bus.SendAsync(key, GuaranteeHarness.Probe(index, key), fireAndForget: true);
    }

    /// <summary>The start race (5d): sent, then the handler starts; it is handled. Mutant: the handler starts at the log's end.</summary>
    [Fact]
    public async Task A_command_sent_just_before_the_handler_subscribed_is_handled()
    {
        var key = NewKey();
        await SendWhileNoHandlerRunsAsync(key, 0);
        await _h.StartHandlerAsync($"dst{key}");
        (await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length == 1, TimeSpan.FromSeconds(20)))
            .Should().BeTrue("a command younger than the time to live at start is handled");
    }

    /// <summary>Default 30 s (5i): sent 20 s before the handler starts: handled. Mutant: a window shorter than configured.</summary>
    [Fact]
    public async Task With_the_default_window_a_command_20_seconds_old_at_start_is_handled()
    {
        var key = NewKey();
        await SendWhileNoHandlerRunsAsync(key, 0);
        await Task.Delay(TimeSpan.FromSeconds(20));
        await _h.StartHandlerAsync($"dst{key}");
        (await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length == 1, TimeSpan.FromSeconds(20))).Should().BeTrue();
    }

    /// <summary>Default 30 s (5i): sent 35 s before the handler starts: skipped. Mutant: no age check (or `&gt;` instead of `&gt;=`
    /// at a 30 s boundary, covered by the configured-window test).</summary>
    [Fact]
    public async Task With_the_default_window_a_command_35_seconds_old_at_start_is_skipped()
    {
        var key = NewKey();
        await SendWhileNoHandlerRunsAsync(key, 0);
        await Task.Delay(TimeSpan.FromSeconds(35));
        await _h.StartHandlerAsync($"dst{key}");
        await Task.Delay(TimeSpan.FromSeconds(5));
        GuaranteeProbeLog.Read(key).Should().BeEmpty("a command older than the time to live at start is not executed (5d, 5i)");
    }

    /// <summary>A configured window (5i "configurable"): 10 s. 5 s old: handled; 15 s old: skipped. Mutant: the setting is ignored.</summary>
    [Fact]
    public async Task A_configured_10_second_window_handles_a_5_second_old_command_and_skips_a_15_second_old_one()
    {
        var key = NewKey();
        await SendWhileNoHandlerRunsAsync(key, 0);
        await Task.Delay(TimeSpan.FromSeconds(10));
        await SendWhileNoHandlerRunsAsync(key, 1);
        await Task.Delay(TimeSpan.FromSeconds(5));
        await _h.StartHandlerAsync($"dst{key}", c => c.ServicesConfig().CommandTimeToLive = TimeSpan.FromSeconds(10));
        await Task.Delay(TimeSpan.FromSeconds(5));
        GuaranteeProbeLog.Read(key).Select(x => x.Index).Should().Equal([1], "15 s old: skipped; 5 s old: handled");
    }

    /// <summary>5h/5i: QueueAsync gets no window of its own. Queued 35 s before the handler starts: skipped, as a SendAsync is
    /// (<see cref="With_the_default_window_a_command_35_seconds_old_at_start_is_skipped"/>). Mutant: QueueAsync's seven-day reply wait
    /// used as its lifetime.</summary>
    [Fact]
    public async Task A_queued_send_older_than_the_window_is_skipped_like_any_other()
    {
        var key = NewKey();
        var bus = await _h.StartSenderBusAsync();
        await bus.QueueAsync(key, GuaranteeHarness.Probe(0, key));
        await Task.Delay(TimeSpan.FromSeconds(35));
        await _h.StartHandlerAsync($"dst{key}");
        await Task.Delay(TimeSpan.FromSeconds(5));
        GuaranteeProbeLog.Read(key).Should().BeEmpty("SendAsync and QueueAsync have the same start-up window (5i)");
    }

    public async Task InitializeAsync() => await store.StartInDocker();
    public async Task DisposeAsync() { await _h.DisposeAsync(); await store.DisposeAsync(); }
}
