using System.Diagnostics;
using System.Reflection;
using FluentAssertions;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.CommandOrder;

/// <summary>
/// Requirement 5j: if the handler process dies after the Started record and before the result, the command is not called again; its
/// outcome is indeterminate. The handler runs in a CHILD process (MicroPlumberd.Tests.HandlerHost) that the test kills in the middle of
/// a call: a real process death after the business effect, before the result. The restart is an ordinary in-process host.
/// </summary>
[Trait("Category", "Integration")]
public class CrashTests(EventStoreServer store, ITestOutputHelper output) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly GuaranteeHarness _h = new(store, output);
    private readonly string _effects = Path.Combine(Path.GetTempPath(), $"mp-crash-effects-{Guid.NewGuid():N}.txt");

    private static readonly string HandlerHostDll = typeof(CrashTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "HandlerHostDll").Value!;

    /// <summary>Starts the child handler host as <paramref name="destination"/> and returns once it printed READY.</summary>
    private async Task<Process> StartChildAsync(string destination)
    {
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, UseShellExecute = false };
        psi.ArgumentList.Add(HandlerHostDll); psi.ArgumentList.Add(destination); psi.ArgumentList.Add(_effects);
        psi.Environment["MP_HANDLER_STORE"] = store.HttpUrl.ToString();   // the test's own throwaway store, passed by environment, never printed
        var child = Process.Start(psi)!;
        var ready = Task.Run(async () => { string? line; while ((line = await child.StandardOutput.ReadLineAsync()) is not null) if (line == "READY") return; });
        await ready.WaitAsync(GuaranteeHarness.Ready);
        return child;
    }

    private string[] Effects() => File.Exists(_effects) ? File.ReadAllLines(_effects) : [];

    /// <summary>Killed after the effect, restarted 2 s later (inside the window): not called again. Mutant: ignore a Started record
    /// without a result on restart → called a second time.</summary>
    [Fact]
    public async Task A_command_whose_handler_died_after_its_effect_is_not_called_again_after_a_restart_inside_the_window()
    {
        var key = Guid.NewGuid().ToString("N"); var destination = $"dst{key}";
        var child = await StartChildAsync(destination);
        var sender = await _h.StartSenderAsync();
        using (var bus = await sender.RentScope())
            await bus.SendAsync(key, GuaranteeHarness.Probe(-4, key), fireAndForget: true);   // -4 % 4 == 0: GuaranteeProbeA, blocks
        (await GuaranteeHarness.WaitUntilAsync(() => Effects().Contains("-4"), TimeSpan.FromSeconds(30))).Should().BeTrue("the call started");
        child.Kill(entireProcessTree: true);
        await child.WaitForExitAsync();

        await Task.Delay(TimeSpan.FromSeconds(2));
        await _h.StartHandlerAsync(destination);
        await Task.Delay(TimeSpan.FromSeconds(5));

        GuaranteeProbeLog.Read(key).Should().BeEmpty("a command with a Started record and no result is not called again (5j)");
        Effects().Count(x => x == "-4").Should().Be(1);
    }

    /// <summary>Killed after the effect, restarted 35 s later (past the window): skipped, not called. Mutant: no age check.</summary>
    [Fact]
    public async Task A_command_whose_handler_died_after_its_effect_is_skipped_after_a_restart_past_the_window()
    {
        var key = Guid.NewGuid().ToString("N"); var destination = $"dst{key}";
        var child = await StartChildAsync(destination);
        var sender = await _h.StartSenderAsync();
        using (var bus = await sender.RentScope())
            await bus.SendAsync(key, GuaranteeHarness.Probe(-4, key), fireAndForget: true);
        (await GuaranteeHarness.WaitUntilAsync(() => Effects().Contains("-4"), TimeSpan.FromSeconds(30))).Should().BeTrue();
        child.Kill(entireProcessTree: true);
        await child.WaitForExitAsync();

        await Task.Delay(TimeSpan.FromSeconds(35));
        await _h.StartHandlerAsync(destination);
        await Task.Delay(TimeSpan.FromSeconds(5));

        GuaranteeProbeLog.Read(key).Should().BeEmpty();
        Effects().Count(x => x == "-4").Should().Be(1);
    }

    public async Task InitializeAsync() => await store.StartInDocker();
    public async Task DisposeAsync()
    {
        await _h.DisposeAsync(); await store.DisposeAsync();
        if (File.Exists(_effects)) File.Delete(_effects);
    }
}
