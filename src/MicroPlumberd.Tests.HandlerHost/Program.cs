// A command handler host for the crash tests. Arguments: <destination> <effects file>. The store comes from MP_HANDLER_STORE (the test
// passes its throwaway store; nothing is printed). It runs CrashableProbeCommandHandler as destination <destination> and prints READY once
// the handler service is subscribed; the test kills it mid-call.
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Tests.App.Srv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var destination = args[0];
var store = Environment.GetEnvironmentVariable("MP_HANDLER_STORE") ?? throw new InvalidOperationException("MP_HANDLER_STORE is not set");
using var host = Host.CreateDefaultBuilder()
    .ConfigureServices(s => s
        .AddSingleton(new CrashableProbeEffects(args[1]))
        .AddPlumberd(KurrentDBClientSettings.Create(store),
            (_, c) => c.Conventions.ServicesConventions().AppCommandStreamConvention = () => $">{destination}")
        .AddCommandHandler<CrashableProbeCommandHandler>())
    .Build();
await host.StartAsync();
await host.Services.GetRequiredService<ICommandHandlerReadiness>().WhenSubscribed.WaitAsync(TimeSpan.FromSeconds(60));
Console.WriteLine("READY");
await host.WaitForShutdownAsync();
