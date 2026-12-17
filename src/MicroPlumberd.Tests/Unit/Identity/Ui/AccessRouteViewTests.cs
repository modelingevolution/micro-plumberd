using Bunit;
using Bunit.TestDoubles;
using FluentAssertions;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Blazor.Components.Navigation;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MicroPlumberd.Tests.Unit.Identity.Ui;

/// <summary>
/// Epic 169 README § "Pages: the router decides": the page is created only when the user holds a permission in the
/// address's nav entry group; otherwise the app's NotAuthorized content shows. Services from the product's registrations.
/// </summary>
public sealed class AccessRouteViewTests : IDisposable
{
    private readonly TestContext _ctx = new();
    private readonly UserIdentifier _clerk = new(Guid.NewGuid());
    private readonly RoleIdentifier _role = RoleIdentifier.New();

    public AccessRouteViewTests()
    {
        _ctx.Services.AddNavigationTestApp(() => _clerk);
        _ctx.AddTestAuthorization().SetAuthorized("clerk");
        _ctx.Services.FoldSalesTree(_clerk, _role);
        InvoicesPage.Created = 0;
    }

    [Fact]
    public void WithoutAPermission_ShowsNotAuthorized_AndCreatesNoPage()
    {
        var view = RenderAt("/invoices/detail/42");

        view.FindAll("[data-testid=not-authorized]").Should().HaveCount(1);
        InvoicesPage.Created.Should().Be(0);
    }

    [Fact]
    public void WithOnePermission_OpensThePage()
    {
        _ctx.Services.Fold($"Role-{_role}", new PermissionGranted { Permission = NavAccessTests.InvoicesModel });

        var view = RenderAt("/invoices/detail/42");

        view.FindAll("[data-testid=invoices-page]").Should().HaveCount(1);
        view.FindAll("[data-testid=not-authorized]").Should().BeEmpty();
    }

    [Fact]
    public void AnAddressNoEntryHolds_OpensForTheSignedInUser()
    {
        RenderAt("/weather").FindAll("[data-testid=invoices-page]").Should().HaveCount(1);
    }

    private IRenderedComponent<AccessRouteView> RenderAt(string address)
    {
        _ctx.Services.GetRequiredService<FakeNavigationManager>().NavigateTo(address);
        return _ctx.RenderComponent<AccessRouteView>(ps => ps
            .Add(v => v.RouteData, new RouteData(typeof(InvoicesPage), new Dictionary<string, object?>()))
            .Add(v => v.NotAuthorized, (AuthenticationState _) => b => b.AddMarkupContent(0, "<p data-testid=\"not-authorized\">no</p>")));
    }

    public void Dispose() => _ctx.Dispose();

    private sealed class InvoicesPage : ComponentBase
    {
        public static int Created;

        public InvoicesPage() => Created++;

        protected override void BuildRenderTree(RenderTreeBuilder builder) =>
            builder.AddMarkupContent(0, "<section data-testid=\"invoices-page\">invoices</section>");
    }
}
