using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.CommandOrder;

/// <summary>
/// Requirement 5f: one behaviour on every path (the persistent path is refused, not silently different); a sessionless command gets an
/// answer and is not executed; the category index is required; and 5d: expired and deleted commands the index still returns (results
/// row A6) are not executed. A real store per class.
/// </summary>
[Trait("Category", "Integration")]
public class RoutesAndSourcesTests(EventStoreServer store, ITestOutputHelper output) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly GuaranteeHarness _h = new(store, output);
    private static string NewKey() => Guid.NewGuid().ToString("N");

    /// <summary>5f.2: persistent command execution cannot read the index (results row A10) and is refused at start, before it subscribes.
    /// Mutant: log instead of refusing → readiness completes.</summary>
    [Fact]
    public async Task Persistent_command_execution_is_refused_at_start()
    {
        var host = _h.StartHandlerHost($"dst{NewKey()}", persistently: true);
        await host.StartAsync().ContinueWith(_ => { });
        var readiness = host.Host.Services.GetRequiredService<ICommandHandlerReadiness>().WhenSubscribed;
        var refused = await Record.ExceptionAsync(() => readiness.WaitAsync(GuaranteeHarness.Ready));
        refused.Should().NotBeNull("the persistent path is refused, never left silently different (5f.2)");
        refused.Should().NotBeOfType<TimeoutException>();
    }

    /// <summary>An application's first start on a store whose category has no command yet is NOT mistaken for a store without the index
    /// (results row A12). Mutant: treat an empty index as "indexing off".</summary>
    [Fact]
    public async Task A_first_start_on_an_empty_category_becomes_ready()
    {
        var act = () => _h.StartHandlerAsync($"dst{NewKey()}");
        await act.Should().NotThrowAsync();
    }

    /// <summary>5f.3: a command with no session is not executed. Control: the same raw append WITH a session runs, so the shape is right.
    /// Mutant: invoke a sessionless command.</summary>
    [Fact]
    public async Task A_command_without_a_session_is_not_executed()
    {
        var key = NewKey();
        await _h.StartHandlerAsync($"dst{key}");
        await _h.AppendRawAsync(1, key, sessionId: Guid.NewGuid());   // control
        await _h.AppendRawAsync(2, key, sessionId: null);
        (await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length >= 1, TimeSpan.FromSeconds(20)))
            .Should().BeTrue("control: the raw shape with a session is executed");
        await Task.Delay(TimeSpan.FromSeconds(3));
        GuaranteeProbeLog.Read(key).Select(x => x.Index).Should().Equal([1], "the sessionless command is not executed (5f.3)");
    }

    /// <summary>5d / results row A6: a command in the start-up window whose session stream was deleted is still returned by the index;
    /// it is not executed. Control: a kept neighbour in the window runs. Mutant: drop the source-visibility read.</summary>
    [Fact]
    public async Task A_command_in_the_window_whose_stream_was_deleted_is_not_executed()
    {
        var key = NewKey();
        var kept = await _h.AppendRawAsync(1, key, Guid.NewGuid());
        var gone = await _h.AppendRawAsync(2, key, Guid.NewGuid());
        await _h.DeleteStreamAsync(gone);
        await _h.StartHandlerAsync($"dst{key}");
        (await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length >= 1, TimeSpan.FromSeconds(20))).Should().BeTrue();
        await Task.Delay(TimeSpan.FromSeconds(3));
        GuaranteeProbeLog.Read(key).Select(x => x.Index).Should().Equal([1], $"{gone} was deleted, {kept} was kept");
    }

    /// <summary>5d.4 as the design answers it: a sender still waiting for a command that is skipped at start (older than the window) gets
    /// its own timeout, no synthetic result. Mutant: a synthetic success reply.</summary>
    [Fact]
    public async Task A_waiting_sender_of_a_skipped_command_times_out()
    {
        var key = NewKey();
        var sender = await _h.StartSenderAsync(replyTimeout: TimeSpan.FromSeconds(50));
        using var bus = await sender.RentScope();
        var waiting = bus.SendAsync(key, GuaranteeHarness.Probe(0, key));
        await Task.Delay(TimeSpan.FromSeconds(35));
        await _h.StartHandlerAsync($"dst{key}");
        await FluentActions.Awaiting(() => waiting).Should().ThrowAsync<TimeoutException>();
        GuaranteeProbeLog.Read(key).Should().BeEmpty();
    }

    public async Task InitializeAsync() => await store.StartInDocker();
    public async Task DisposeAsync() { await _h.DisposeAsync(); await store.DisposeAsync(); }
}

/// <summary>
/// Requirement 5c and the owner's floor (§3): one handler delivers a named queue in commit order across command types, sessions and
/// sending applications; and 5f.4: a store restarted while the handler is subscribed loses nothing and repeats nothing. On disk, so the
/// store can restart.
/// </summary>
[Trait("Category", "Integration")]
public class OrderAndStoreRestartTests(EventStoreServer store, ITestOutputHelper output) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly GuaranteeHarness _h = new(store, output);

    private static async Task SendInterleavedAsync(IReadOnlyList<ICommandBusPool> apps, string key, CommandQueue queue, int from, int count)
    {
        var sessions = new List<ICommandBusOwner>();
        foreach (var app in apps) for (var s = 0; s < 10; s++) sessions.Add(await app.RentScope());   // 3 apps x 10 sessions
        try
        {
            var next = from;
            await Task.WhenAll(apps.Select((_, a) => Task.Run(async () =>
            {
                var mine = sessions.Skip(a * 10).Take(10).ToArray(); var k = 0;
                while (true)
                {
                    var i = Interlocked.Increment(ref next) - 1;
                    if (i >= from + count) return;
                    await mine[k++ % mine.Length].SendAsync(key, GuaranteeHarness.Probe(i, key), queue, fireAndForget: true);
                }
            })));
        }
        finally { foreach (var s in sessions) s.Dispose(); }
    }

    /// <summary>6000 commands, 4 types, 30 sessions of 3 sending applications, one named queue: invocation order = the index's (commit)
    /// order. Mutant: restore the join over one stream per type (clusters by type on catch-up), or dispatch unqueued.</summary>
    [Fact]
    public async Task One_named_queue_runs_in_commit_order_across_types_sessions_and_applications()
    {
        var key = Guid.NewGuid().ToString("N");
        await _h.StartHandlerAsync($"dst{key}");
        var apps = new[] { await _h.StartSenderAsync(), await _h.StartSenderAsync(), await _h.StartSenderAsync() };
        await SendInterleavedAsync(apps, key, $"q/{key}", 0, 6000);
        await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length >= 6000, TimeSpan.FromMinutes(5));
        var committed = (await _h.IndexedAsync(key)).Select(x => x.Index).ToList();
        committed.Should().HaveCount(6000);
        GuaranteeProbeLog.Read(key).Select(x => x.Index).Should().Equal(committed, "one named queue runs in commit order (5c)");
    }

    /// <summary>The store restarts while the handler is subscribed, between two batches of sends: every command runs exactly once.
    /// Mutant: resubscribe from the start of the window (repeats) or from the log end (loses).</summary>
    [Fact]
    public async Task A_store_restart_while_subscribed_loses_nothing_and_repeats_nothing()
    {
        var key = Guid.NewGuid().ToString("N");
        await _h.StartHandlerAsync($"dst{key}");
        var apps = new[] { await _h.StartSenderAsync() };
        await SendInterleavedAsync(apps, key, $"q/{key}", 0, 300);
        await store.Restart(TimeSpan.FromSeconds(2));
        await SendInterleavedAsync(apps, key, $"q/{key}", 300, 300);
        await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length >= 600, TimeSpan.FromMinutes(3));
        await Task.Delay(TimeSpan.FromSeconds(5));
        GuaranteeProbeLog.Read(key).Select(x => x.Index).Should().OnlyHaveUniqueItems().And.BeEquivalentTo(Enumerable.Range(0, 600));
    }

    public async Task InitializeAsync() => await store.StartInDocker(wait: true, inMemory: false);
    public async Task DisposeAsync() { await _h.DisposeAsync(); await store.DisposeAsync(); }
}
