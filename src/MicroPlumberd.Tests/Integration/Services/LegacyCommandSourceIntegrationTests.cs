using System.Collections.Concurrent;
using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace MicroPlumberd.Tests.Integration.Services;

public class LegacyCommandSourceIntegrationTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EventStoreDb_24_10_handles_commands_through_the_join_and_warns_once()
    {
        await using var store = new EventStoreServer();
        await store.StartInDocker("eventstore/eventstore:24.10", "EVENTSTORE");
        var settings = store.GetEventStoreSettings();
        var key = Guid.NewGuid().ToString("N");
        var appStream = $">legacy-command-source-{key}";
        var logger = new StartupLogger();

        using var handler = new TestAppHost(output).Configure(services => services
            .AddSingleton<ILogger<CommandHandlerService>>(logger)
            .AddPlumberd(settings, (_, config) =>
                config.Conventions.ServicesConventions().AppCommandStreamConvention = () => appStream)
            .AddCommandHandler<OrderedKindsCommandHandler>());
        var handlerServices = await handler.StartAsync();
        await handlerServices.GetRequiredService<ICommandHandlerReadiness>().WhenSubscribed.WaitAsync(TimeSpan.FromSeconds(60));

        using var sender = new TestAppHost(output).Configure(services => services.AddPlumberd(settings));
        var bus = (await sender.StartAsync()).GetRequiredService<ICommandBus>();
        CommandQueue queue = $"test/{key}";
        for (var i = 0; i < 12; i++)
        {
            object command = i % 2 == 0 ? new OrderedKindA { Index = i } : new OrderedKindB { Index = i };
            await bus.SendAsync(key, command, queue, timeout: TimeSpan.FromSeconds(15));
        }

        OrderedKindsLog.Read(key).Should().Equal(Enumerable.Range(0, 12));
        await using var projections = new KurrentDBProjectionManagementClient(settings);
        (await projections.GetStatusAsync(appStream))!.Status.Should().Be("Running");
        logger.Warnings.Should().ContainSingle()
            .Which.Should().Contain("24.10").And.Contain("KurrentDB 25.1 or later with indexing enabled");
        await handler.Host.StopAsync();
    }

    private sealed class StartupLogger : ILogger<CommandHandlerService>
    {
        public ConcurrentQueue<string> Warnings { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) Warnings.Enqueue(formatter(state, exception));
        }
    }
}
