using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FluentAssertions;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary><c>RequirePermission&lt;T&gt;()</c> on a query endpoint, in a real web app with ASP.NET authorization.</summary>
public class RequirePermissionTests
{
    private sealed class InvoicesModel;
    private sealed class OrdersModel;

    /// <summary>The request's permissions: the ones listed are held.</summary>
    private sealed class Grants(params PermissionId[] held) : IPermissionContext
    {
        public Access For(PermissionId permission) => new(held.Contains(permission));
    }

    /// <summary>Signs in the caller who sends <c>X-User</c>: a refusal is then a 403.</summary>
    private sealed class HeaderAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(Request.Headers.TryGetValue("X-User", out var user)
                ? AuthenticateResult.Success(new AuthenticationTicket(
                    new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.ToString())], "Header")), "Header"))
                : AuthenticateResult.NoResult());
    }

    [Fact]
    public async Task ACallerWhoDoesNotHoldIt_Gets403()
    {
        await using var app = await Start();

        (await Get(app, "/invoices")).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ACallerWhoHoldsIt_GetsTheAnswer_AsTheAdministratorWhoHoldsEverything_AndAsInOpenMode()
    {
        await using var app = await Start(PermissionId.Of<InvoicesModel>());

        (await Get(app, "/invoices")).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task EachEndpointAsksForItsOwnPermission()
    {
        await using var app = await Start(PermissionId.Of<InvoicesModel>());

        (await Get(app, "/invoices")).Should().Be(HttpStatusCode.OK);
        (await Get(app, "/orders")).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TheEndpointsMetadata_NamesThePermission()
    {
        await using var app = await Start();

        var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == "/invoices");

        endpoint.Metadata.GetMetadata<AuthorizationPolicy>()!.Requirements.OfType<PermissionRequirement>()
            .Select(r => r.Permission).Should().Equal(PermissionId.Of<InvoicesModel>());
    }

    private static async Task<WebApplication> Start(params PermissionId[] held)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("Header").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("Header", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddScoped<IPermissionContext>(_ => new Grants(held));
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/invoices", () => "rows").RequirePermission<InvoicesModel>();
        app.MapGet("/orders", () => "rows").RequirePermission<OrdersModel>();
        await app.StartAsync();
        return app;
    }

    /// <summary>A signed-in caller's GET.</summary>
    private static async Task<HttpStatusCode> Get(WebApplication app, string path)
    {
        using var client = new HttpClient
        {
            BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First())
        };
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-User", "us-1");
        return (await client.SendAsync(request)).StatusCode;
    }
}
