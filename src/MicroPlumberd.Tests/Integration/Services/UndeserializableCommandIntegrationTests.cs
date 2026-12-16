using System.Text;
using FluentAssertions;
using FluentAssertions.Execution;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.Services;

/// <summary>
/// A stored command that the handler side cannot read back, in a named queue, through a real store, under the default error policy
/// (owner's side 2026-12-15: "a stored command that cannot be deserialized must be answered as failed and skipped, never block its queue
/// forever").
/// </summary>
public class UndeserializableCommandIntegrationTests(EventStoreServer eventStore, ITestOutputHelper output)
    : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    /// <summary>How long a sender waits for its answer: far below the default policy's 30 s retry delay.</summary>
    private static readonly TimeSpan AnswerWithin = TimeSpan.FromSeconds(10);

    private readonly TestAppHost _server = new(output);
    private readonly TestAppHost _client = new(output);

    private async Task<ICommandBus> StartAsync()
    {
        _server.Configure(x => x
            .AddPlumberd(eventStore.GetEventStoreSettings(), (_, c) => c.ServicesConfig().CommandLookBack = TimeSpan.Zero)
            .AddCommandHandler<QueuedWorkCommandHandler>());
        await _server.StartAsync();
        await _server.Host.Services.GetRequiredService<ICommandHandlerReadiness>().WhenSubscribed.WaitAsync(TimeSpan.FromSeconds(60));

        var client = await _client.Configure(x => x
                .AddPlumberd(eventStore.GetEventStoreSettings(), (_, c) => c.ServicesConfig().DefaultTimeout = AnswerWithin))
            .StartAsync();
        return client.GetRequiredService<ICommandBus>();
    }

    [Fact]
    public async Task A_stored_command_that_cannot_be_read_back_is_answered_as_failed_and_the_next_command_of_its_queue_runs()
    {
        var bus = await StartAsync();
        var key = Guid.NewGuid().ToString("N");
        CommandQueue queue = $"test/{key}";

        var badAnswer = await AnswerOf(bus.SendAsync(key, new QueuedWorkCarryingAPart { Label = "bad", Part = new QueuedWorkBolt("M8") }, queue));
        var goodAnswer = await AnswerOf(bus.SendAsync(key, new QueuedWork { Label = "good" }, queue));

        using (new AssertionScope())
        {
            badAnswer.Should().BeOfType<FaultException>("its sender is answered as failed, as for a handler failure, not left to wait out its timeout");
            badAnswer?.Message.Should().Match("Stored event 'QueuedWorkCarryingAPart' #0 in stream '>SessionIn-*' could not be deserialized (NotSupportedException).");
            goodAnswer.Should().BeNull("the next command of the same queue runs");
            QueuedWorkLog.Read(key).Should().Equal("good start", "good end");
        }
    }

    [Fact]
    public async Task An_unreadable_command_whose_session_cannot_be_read_is_skipped_and_the_next_command_of_its_queue_runs()
    {
        var bus = await StartAsync();
        var key = Guid.NewGuid().ToString("N");
        var queue = $"test/{key}";

        // Written straight to a session-in stream: a payload that cannot be read, and metadata whose session is not a Guid.
        await using (var store = new KurrentDBClient(eventStore.GetEventStoreSettings()))
            await store.AppendToStreamAsync($">SessionIn-{Guid.NewGuid()}", StreamState.Any,
            [
                new EventData(Uuid.NewUuid(), nameof(QueuedWorkCarryingAPart), Encoding.UTF8.GetBytes("""{"Label":"bad","Part":{}}"""),
                    Encoding.UTF8.GetBytes($$"""{"RecipientId":"{{key}}","SessionId":"not-a-guid","Queue":"{{queue}}"}"""))
            ]);
        var goodAnswer = await AnswerOf(bus.SendAsync(key, new QueuedWork { Label = "good" }, queue));

        using (new AssertionScope())
        {
            goodAnswer.Should().BeNull("the unreadable command is skipped and the next command of its queue runs");
            QueuedWorkLog.Read(key).Should().Equal("good start", "good end");
        }
    }

    /// <summary>What the sender saw: null when the command succeeded, else the exception it got.</summary>
    private async Task<Exception?> AnswerOf(Task send)
    {
        var started = DateTime.UtcNow;
        try
        {
            await send;
            output.WriteLine($"answer after {DateTime.UtcNow - started}: success");
            return null;
        }
        catch (Exception ex)
        {
            output.WriteLine($"answer after {DateTime.UtcNow - started}: {ex.GetType().FullName}: {ex.Message}");
            return ex;
        }
    }

    public async Task InitializeAsync() => await eventStore.StartInDocker();

    public async Task DisposeAsync()
    {
        _client.Dispose();
        _server.Dispose();
        await eventStore.DisposeAsync();
    }
}
