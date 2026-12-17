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

    /// <summary>The request's permissions: one answer for every permission.</summary>
    private sealed class Grants(bool granted) : IPermissionContext
    {
        public Access For(PermissionId permission) => new(granted);
    }

    /// <summary>Signs in the caller who sends <c>X-User</c>; anyone else is anonymous.</summary>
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
        await using var app = await Start(granted: false);

        (await Get(app, signedIn: true)).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ACallerWhoHoldsIt_GetsTheAnswer_AsTheAdministratorWhoHoldsEverything_AndAsInOpenMode()
    {
        await using var app = await Start(granted: true);

        (await Get(app, signedIn: true)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AnAnonymousCaller_Gets401()
    {
        await using var app = await Start(granted: false);

        (await Get(app, signedIn: false)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TheEndpointsMetadata_NamesThePermission()
    {
        await using var app = await Start(granted: true);

        var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == "/invoices");

        endpoint.Metadata.GetMetadata<AuthorizationPolicy>()!.Requirements.OfType<PermissionRequirement>()
            .Select(r => r.Permission).Should().Equal(PermissionId.Of<InvoicesModel>());
    }

    private static async Task<WebApplication> Start(bool granted)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("Header").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("Header", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddScoped<IPermissionContext>(_ => new Grants(granted));
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/invoices", () => "rows").RequirePermission<InvoicesModel>();
        await app.StartAsync();
        return app;
    }

    private static async Task<HttpStatusCode> Get(WebApplication app, bool signedIn)
    {
        using var client = new HttpClient
        {
            BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First())
        };
        var request = new HttpRequestMessage(HttpMethod.Get, "/invoices");
        if (signedIn) request.Headers.Add("X-User", "us-1");
        return (await client.SendAsync(request)).StatusCode;
    }
}
