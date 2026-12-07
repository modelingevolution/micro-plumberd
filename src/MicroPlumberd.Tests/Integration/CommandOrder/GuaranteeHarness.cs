using System.Text;
using System.Text.Json;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.CommandOrder;

/// <summary>
/// Hosts and store access for the feature-003 guarantee tests: handler hosts named by their destination, sender buses, and raw reads of
/// the store (the category index, session-out) so a test can check what the store holds, not what the library reports.
/// One instance per test; it disposes every host it started.
/// </summary>
internal sealed class GuaranteeHarness(EventStoreServer store, ITestOutputHelper output) : IAsyncDisposable
{
    public static readonly TimeSpan Ready = TimeSpan.FromSeconds(60);
    private readonly List<TestAppHost> _hosts = new();
    public KurrentDBClientSettings Settings => store.GetEventStoreSettings();

    /// <summary>A handler host of <see cref="GuaranteeProbeCommandHandler"/> running as destination <paramref name="destination"/>
    /// (its app command stream is ">{destination}"). Returns after the handler service reports ready.</summary>
    public async Task<TestAppHost> StartHandlerAsync(string destination, Action<IPlumberConfig>? configure = null, bool persistently = false)
    {
        var host = StartHandlerHost(destination, configure, persistently);
        await host.StartAsync();
        await host.Host.Services.GetRequiredService<ICommandHandlerReadiness>().WhenSubscribed.WaitAsync(Ready);
        return host;
    }

    /// <summary>The same host, started but not awaited for readiness: for tests whose start must FAIL.</summary>
    public TestAppHost StartHandlerHost(string destination, Action<IPlumberConfig>? configure = null, bool persistently = false)
    {
        var host = new TestAppHost(output);
        host.Configure(x => x
            .AddSingleton(new GuaranteeProbeDestination(destination))
            .AddPlumberd(Settings, (_, c) =>
            {
                c.Conventions.ServicesConventions().AppCommandStreamConvention = () => $">{destination}";
                configure?.Invoke(c);
            })
            .AddCommandHandler<GuaranteeProbeCommandHandler>(persistently: persistently));
        _hosts.Add(host);
        return host;
    }

    /// <summary>A sender application: its command bus pool. Each rented scope is one sender session (CommandBus.SessionId).</summary>
    public async Task<ICommandBusPool> StartSenderAsync(TimeSpan? replyTimeout = null) =>
        (await StartSenderHostAsync(replyTimeout)).GetRequiredService<ICommandBusPool>();

    /// <summary>A sender application's <see cref="ICommandBus"/> (for QueueAsync, which rents its own session per call).</summary>
    public async Task<ICommandBus> StartSenderBusAsync(TimeSpan? replyTimeout = null) =>
        (await StartSenderHostAsync(replyTimeout)).GetRequiredService<ICommandBus>();

    private async Task<IServiceProvider> StartSenderHostAsync(TimeSpan? replyTimeout)
    {
        var host = new TestAppHost(output);
        _hosts.Add(host);
        return await host.Configure(x => x.AddPlumberd(Settings,
            (_, c) => c.ServicesConfig().DefaultTimeout = replyTimeout ?? TimeSpan.FromSeconds(30))).StartAsync();
    }

    public static object Probe(int index, string key, Guid? id = null) => (index % 4) switch
    {
        0 => new GuaranteeProbeA { Id = id ?? Guid.NewGuid(), Key = key, Index = index },
        1 => new GuaranteeProbeB { Id = id ?? Guid.NewGuid(), Key = key, Index = index },
        2 => new GuaranteeProbeC { Id = id ?? Guid.NewGuid(), Key = key, Index = index },
        _ => new GuaranteeProbeD { Id = id ?? Guid.NewGuid(), Key = key, Index = index },
    };

    /// <summary>The probe commands of <paramref name="key"/> in the store's category index of the session streams, in the index's order
    /// (= commit order, results row A2): (index, original stream, original position).</summary>
    public async Task<List<(int Index, string Stream, Position Position)>> IndexedAsync(string key)
    {
        await using var client = new KurrentDBClient(Settings);
        var list = new List<(int, string, Position)>();
        await foreach (var e in client.ReadAllAsync(Direction.Forwards, Position.Start, StreamFilter.Prefix("$idx-ce->SessionIn"),
                           maxCount: long.MaxValue, resolveLinkTos: true))
        {
            using var doc = JsonDocument.Parse(e.Event.Data);
            if (doc.RootElement.TryGetProperty("Key", out var k) && k.GetString() == key)
                list.Add((doc.RootElement.GetProperty("Index").GetInt32(), e.Event.EventStreamId, e.Event.Position));
        }
        return list;
    }

    /// <summary>Every record of a session-out stream: (event type, data).</summary>
    public async Task<List<(string Type, string Data)>> SessionOutAsync(Guid sessionId)
    {
        await using var client = new KurrentDBClient(Settings);
        var list = new List<(string, string)>();
        try
        {
            await foreach (var e in client.ReadStreamAsync(Direction.Forwards, $">SessionOut-{sessionId}", StreamPosition.Start))
                list.Add((e.Event.EventType, Encoding.UTF8.GetString(e.Event.Data.Span)));
        }
        catch (StreamNotFoundException) { }
        return list;
    }

    /// <summary>Appends a probe command directly to a session-in stream in the shape the command bus writes (CommandBus.cs:149-177),
    /// with or without a session. Used for the sessionless case and its control.</summary>
    public async Task<string> AppendRawAsync(int index, string key, Guid? sessionId)
    {
        await using var client = new KurrentDBClient(Settings);
        var session = sessionId ?? Guid.NewGuid();
        var stream = $">SessionIn-{session}";
        var command = (GuaranteeProbeA)Probe(index * 4, key);
        command.Index = index;
        object metadata = sessionId is { } s
            ? new { CorrelationId = command.Id, CausationId = command.Id, RecipientId = key, SessionId = s }
            : new { CorrelationId = command.Id, CausationId = command.Id, RecipientId = key };
        await client.AppendToStreamAsync(stream, StreamState.Any,
        [
            new EventData(Uuid.NewUuid(), nameof(GuaranteeProbeA), JsonSerializer.SerializeToUtf8Bytes(command),
                JsonSerializer.SerializeToUtf8Bytes(metadata))
        ]);
        return stream;
    }

    public async Task DeleteStreamAsync(string stream)
    {
        await using var client = new KurrentDBClient(Settings);
        await client.DeleteAsync(stream, StreamState.Any);
    }

    public static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan within)
    {
        var until = DateTime.UtcNow + within;
        while (DateTime.UtcNow < until)
        {
            if (condition()) return true;
            await Task.Delay(100);
        }
        return condition();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var h in _hosts)
        {
            try { if (h.Host is not null) await h.Host.StopAsync(TimeSpan.FromSeconds(10)); } catch (Exception ex) { output.WriteLine($"host stop: {ex.Message}"); }
            h.Dispose();
        }
    }
}
