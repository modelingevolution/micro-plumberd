using System.Text.Json;
using FluentAssertions;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Blazor;
using MicroPlumberd.Services.Identity.Blazor.Components.Navigation;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>
/// Epic 169 README § "Pages: the router decides" and § "NavMenu": an address opens, and its entry shows, when the user
/// holds at least one permission, read or write, at any depth under its nav entry's group. Built from the product's
/// registrations (<c>AddPermissionTree</c>, <c>AddPlumberdIdentity</c>, <c>AddNavEntry</c>).
/// </summary>
public sealed class NavAccessTests : IDisposable
{
    internal static readonly PermissionId InvoicesModel = new("App.InvoicesModel");
    internal static readonly PermissionId IssueInvoice = new("App.IssueInvoice");
    internal static readonly PermissionGroupId Sales = new("Sales");
    internal static readonly PermissionGroupId Invoices = new("Sales.Invoices");

    private readonly UserIdentifier _clerk = new(Guid.NewGuid());
    private readonly RoleIdentifier _role = RoleIdentifier.New();
    private readonly ServiceProvider _services;

    public NavAccessTests()
    {
        var services = new ServiceCollection();
        services.AddNavigationTestApp(() => _clerk);
        _services = services.BuildServiceProvider();
        _services.FoldSalesTree(_clerk, _role);
    }

    [Fact]
    public void WithoutAPermissionInTheGroup_TheAddressIsRefused()
    {
        Access().For("/sales").IsGranted.Should().BeFalse();
    }

    [Theory]
    [InlineData("App.InvoicesModel")]
    [InlineData("App.IssueInvoice")]
    public void OnePermission_ReadOrWrite_InASubGroup_OpensTheAddress(string permission)
    {
        _services.Fold($"Role-{_role}", new PermissionGranted { Permission = new PermissionId(permission) });

        Access().For("/sales").IsGranted.Should().BeTrue();
    }

    [Theory]
    [InlineData("/invoices/detail/42")]
    [InlineData("invoices")]
    [InlineData("invoices?page=2")]
    public void AnAddressUnderTheEntrysPath_BelongsToTheEntry(string address)
    {
        Access().For(address).IsGranted.Should().BeFalse();

        _services.Fold($"Role-{_role}", new PermissionGranted { Permission = IssueInvoice });

        Access().For(address).IsGranted.Should().BeTrue();
    }

    [Theory]
    [InlineData("/weather")]
    [InlineData("/invoicesarchive")]
    public void AnAddressNoEntryHolds_IsOpen(string address)
    {
        Access().For(address).IsGranted.Should().BeTrue();
    }

    private INavAccess Access() => _services.CreateScope().ServiceProvider.GetRequiredService<INavAccess>();

    public void Dispose() => _services.Dispose();
}

/// <summary>The app the navigation tests describe: entries <c>/sales</c> → Sales and <c>/invoices</c> → Sales.Invoices.</summary>
internal static class NavigationTestApp
{
    public static IServiceCollection AddNavigationTestApp(this IServiceCollection services, Func<UserIdentifier?> signedIn)
    {
        services.AddTestApp(PermissionTestServices.NoStore);
        services.AddPlumberdIdentity((_, _) => Task.FromResult(signedIn()?.ToString()!), _ => new ValueTask<Flow>(Flow.Component));
        return services
            .AddNavEntry("/sales", NavAccessTests.Sales)
            .AddNavEntry("/invoices", NavAccessTests.Invoices);
    }

    /// <summary>Sales holds Sales.Invoices, which holds a read model and a command; the clerk is in a role with no grants.</summary>
    public static void FoldSalesTree(this IServiceProvider services, UserIdentifier clerk, RoleIdentifier role)
    {
        var app = services.GetRequiredService<PermissionTreeSource>();
        var tree = new PermissionTreeDefined
        {
            Groups =
            [
                new PermissionGroupNode
                {
                    Group = NavAccessTests.Sales,
                    Groups =
                    [
                        new PermissionGroupNode
                        {
                            Group = NavAccessTests.Invoices, Groups = [],
                            Permissions =
                            [
                                new PermissionNode { Permission = NavAccessTests.InvoicesModel, Kind = PermissionKind.Read },
                                new PermissionNode { Permission = NavAccessTests.IssueInvoice, Kind = PermissionKind.Write }
                            ]
                        }
                    ],
                    Permissions = []
                }
            ],
            Permissions = []
        };
        var stream = $"{PermissionTreeStream.Category}-{app.Name}";
        Fold(services.GetRequiredService<PermissionTreeModel>(), stream, tree);
        services.Fold(stream, tree);
        services.Fold($"Authorization-{clerk}", new RoleAdded { RoleId = role });
    }

    /// <summary>Folds an event into the effective permissions.</summary>
    public static void Fold(this IServiceProvider services, string stream, object ev) =>
        Fold(services.GetRequiredService<EffectivePermissionsModel>(), stream, ev);

    private static void Fold(object model, string stream, object ev) =>
        ((IEventHandler)model).Handle(new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, stream, JsonDocument.Parse("{}").RootElement), ev)
            .GetAwaiter().GetResult();
}
