using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.CommandOrder;

/// <summary>
/// Requirement 5j (reworded by the ruling on reading A): a command is invoked at most once per SENT command per destination; a Started
/// record goes to the sender's session-out before the handler is called; a second send runs even with the same command id; two
/// destinations each run it. A real store per class; every test reads only its own key.
/// </summary>
[Trait("Category", "Integration")]
public class AtMostOncePerSentCommandTests(EventStoreServer store, ITestOutputHelper output) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly GuaranteeHarness _h = new(store, output);
    private static string NewKey() => Guid.NewGuid().ToString("N");

    /// <summary>A handler restarted inside the window does not call any command a second time (each has a result).
    /// Mutant: skip the session-out check at admission → every command of the window runs twice.</summary>
    [Fact]
    public async Task A_restart_inside_the_window_calls_nothing_a_second_time()
    {
        var key = NewKey(); var destination = $"dst{key}";
        var sender = await _h.StartSenderAsync();
        var handler = await _h.StartHandlerAsync(destination);
        using (var bus = await sender.RentScope())
            for (var i = 0; i < 20; i++) await bus.SendAsync(key, GuaranteeHarness.Probe(i, key));   // waits for each result
        await handler.Host.StopAsync();
        await Task.Delay(TimeSpan.FromSeconds(5));
        await _h.StartHandlerAsync(destination);
        await Task.Delay(TimeSpan.FromSeconds(5));

        GuaranteeProbeLog.Read(key).Select(x => x.Index).Should().Equal(Enumerable.Range(0, 20), "each command ran once, none again after the restart");
    }

    /// <summary>A crash after Started (the handler was entered, no result was written) and a restart inside the window: the
    /// command is not called again; session-out holds its Started and no result (indeterminate).
    /// Mutant: admit when Started is found without a result → the command runs a second time.</summary>
    [Fact]
    public async Task A_crash_after_Started_is_not_called_again_after_a_restart()
    {
        var key = NewKey(); var destination = $"dst{key}";
        var handler = await _h.StartHandlerAsync(destination);
        var sender = await _h.StartSenderAsync();
        using (var bus = await sender.RentScope())
            await bus.SendAsync(key, GuaranteeHarness.Probe(GuaranteeProbeCommandHandler.Hangs, key), fireAndForget: true);
        (await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length == 1, TimeSpan.FromSeconds(20))).Should().BeTrue();
        await handler.Host.StopAsync();   // the call never returned: no result

        await _h.StartHandlerAsync(destination);
        await Task.Delay(TimeSpan.FromSeconds(5));

        GuaranteeProbeLog.Read(key).Should().HaveCount(1, "a command started and never finished is not called again");
        var input = (await _h.IndexedAsync(key)).Single();
        var records = (await _h.SessionOutAsync(Guid.Parse(input.Stream[">SessionIn-".Length..]))).Select(r => r.Type).ToList();
        records.Should().ContainSingle(t => CommandAdmission.IsStarted(t)).And.NotContain(t => t.EndsWith("Executed", StringComparison.Ordinal));
    }

    /// <summary>The same command object sent twice on one session is two sends: both run.
    /// Mutant: match the claim on the command id instead of the input event id → the second send is skipped.</summary>
    [Fact]
    public async Task The_same_command_id_sent_twice_in_one_session_runs_twice()
    {
        var key = NewKey();
        await _h.StartHandlerAsync($"dst{key}");
        var sender = await _h.StartSenderAsync();
        var command = GuaranteeHarness.Probe(0, key);
        using (var bus = await sender.RentScope())
        {
            await bus.SendAsync(key, command);
            await bus.SendAsync(key, command);
        }
        GuaranteeProbeLog.Read(key).Should().HaveCount(2, "a second send is a new command (requirement 5j as ruled)");
    }

    /// <summary>The same command id sent from two sessions runs twice. Mutant: claim keyed by command id across sessions.</summary>
    [Fact]
    public async Task The_same_command_id_sent_from_two_sessions_runs_twice()
    {
        var key = NewKey();
        await _h.StartHandlerAsync($"dst{key}");
        var sender = await _h.StartSenderAsync();
        var id = Guid.NewGuid();
        using var first = await sender.RentScope();
        using var second = await sender.RentScope();
        await first.SendAsync(key, GuaranteeHarness.Probe(0, key, id));
        await second.SendAsync(key, GuaranteeHarness.Probe(1, key, id));
        GuaranteeProbeLog.Read(key).Should().HaveCount(2);
    }

    /// <summary>A recurring resend of one stored command (the cron's shape: the same inner id, a new rent each run) runs every time.
    /// Mutant: the bus reuses the command id as the event id → a reused bus's repeat is dropped by the store (results row I1).</summary>
    [Fact]
    public async Task A_recurring_resend_of_one_stored_command_runs_every_time()
    {
        var key = NewKey();
        await _h.StartHandlerAsync($"dst{key}");
        var sender = await _h.StartSenderAsync();
        var id = Guid.NewGuid();
        for (var run = 0; run < 4; run++)
        {
            using var bus = await sender.RentScope();
            await bus.SendAsync(key, GuaranteeHarness.Probe(0, key, id));
        }
        GuaranteeProbeLog.Read(key).Should().HaveCount(4, "each run of a recurring job is a new send");
    }

    /// <summary>Two destinations handling one command type each run it once; one's records do not suppress the other's.
    /// Mutant: match Started/results without the destination → the second destination skips it.</summary>
    [Fact]
    public async Task Two_destinations_handling_one_type_each_run_a_command_once()
    {
        var key = NewKey();
        await _h.StartHandlerAsync($"dstA{key}");
        await _h.StartHandlerAsync($"dstB{key}");
        var sender = await _h.StartSenderAsync();
        using (var bus = await sender.RentScope())
            await bus.SendAsync(key, GuaranteeHarness.Probe(0, key), fireAndForget: true);
        await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length >= 2, TimeSpan.FromSeconds(30));
        await Task.Delay(TimeSpan.FromSeconds(3));
        GuaranteeProbeLog.Read(key).Select(x => x.Destination).Should().BeEquivalentTo([$"dstA{key}", $"dstB{key}"]);
    }

    /// <summary>Two instances of ONE destination (a deployment error the design documents): each command is called at most once.
    /// Mutant: append Started with StreamState.Any → both instances call it.</summary>
    [Fact]
    public async Task Two_instances_of_one_destination_call_each_command_at_most_once()
    {
        var key = NewKey(); var destination = $"dst{key}";
        await _h.StartHandlerAsync(destination);
        await _h.StartHandlerAsync(destination);
        var sender = await _h.StartSenderAsync();
        using (var bus = await sender.RentScope())
            for (var i = 0; i < 50; i++) await bus.SendAsync(key, GuaranteeHarness.Probe(i, key), fireAndForget: true);
        await GuaranteeHarness.WaitUntilAsync(() => GuaranteeProbeLog.Read(key).Length >= 50, TimeSpan.FromSeconds(60));
        await Task.Delay(TimeSpan.FromSeconds(3));
        GuaranteeProbeLog.Read(key).Select(x => x.Index).Should().OnlyHaveUniqueItems().And.HaveCount(50);
    }

    /// <summary>Before the handler is called, the sender's session-out holds a Started record for the command, followed by its result.
    /// Mutant: write Started after the call (or not at all).</summary>
    [Fact]
    public async Task A_Started_record_precedes_the_result_in_the_senders_session_out()
    {
        var key = NewKey();
        await _h.StartHandlerAsync($"dst{key}");
        var sender = await _h.StartSenderAsync();
        using (var bus = await sender.RentScope())
            await bus.SendAsync(key, GuaranteeHarness.Probe(0, key));
        var input = (await _h.IndexedAsync(key)).Single();
        var session = Guid.Parse(input.Stream[">SessionIn-".Length..]);
        var records = (await _h.SessionOutAsync(session)).Select(r => r.Type).ToList();
        output.WriteLine(string.Join(", ", records));
        var started = records.FindIndex(CommandAdmission.IsStarted);
        var result = records.FindIndex(t => t.EndsWith("Executed", StringComparison.Ordinal));
        started.Should().BeGreaterThanOrEqualTo(0, "requirement 5j: a Started record is written before the handler is called");
        result.Should().BeGreaterThan(started);
    }

    public async Task InitializeAsync() => await store.StartInDocker();
    public async Task DisposeAsync() { await _h.DisposeAsync(); await store.DisposeAsync(); }
}
