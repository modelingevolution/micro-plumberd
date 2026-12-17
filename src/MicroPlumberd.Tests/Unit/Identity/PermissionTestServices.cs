using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Tests.App.Domain;
using MicroPlumberd.Tests.App.Infrastructure;
using MicroPlumberd.Tests.App.Srv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>
/// The app the permission tests describe, registered with the product's own calls: a command handler
/// (<see cref="BooCommandHandler"/>), a read model (<see cref="FooModel"/>) and <c>AddPermissionTree</c> over this test
/// assembly, whose embedded <c>Unit/Identity/permissions.yaml</c> groups them.
/// </summary>
internal static class PermissionTestServices
{
    public static void AddTestApp(this IServiceCollection services, KurrentDBClientSettings settings, bool withFooModel = true,
        bool scopedCommandBus = true)   // the bus the products register (ERP, rocket-welder2)
    {
        services.AddLogging();
        services.AddPlumberd(settings, scopedCommandBus: scopedCommandBus);
        services.AddScopedCommandHandler<BooCommandHandler>();
        if (withFooModel)
        {
            services.AddSingleton<InMemoryAssertionDb>();
            services.AddSingletonEventHandler<FooModel>();
        }
        services.AddPermissionTree(typeof(PermissionTestServices).Assembly);
    }

    public static PermissionTreeWriter Writer(this IServiceProvider services) =>
        services.GetServices<IHostedService>().OfType<PermissionTreeWriter>().Single();

    /// <summary>A store address that is never connected to: building the tree reads only the registrations.</summary>
    public static KurrentDBClientSettings NoStore => KurrentDBClientSettings.Create("esdb://localhost:1?tls=false");
}
