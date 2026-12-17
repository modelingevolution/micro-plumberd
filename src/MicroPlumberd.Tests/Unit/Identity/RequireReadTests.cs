using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary><c>RequireRead&lt;TReadModel&gt;()</c> on a query endpoint, in a real web app.</summary>
public class RequireReadTests
{
    private sealed class InvoicesModel;

    /// <summary>The request's permissions: one answer for every permission.</summary>
    private sealed class Grants(bool granted) : IPermissionContext
    {
        public Access For(PermissionId permission) => new(granted);
    }

    [Fact]
    public async Task ACallerWhoMayNotRead_Gets403WithThePermissionId()
    {
        await using var app = await Start(granted: false);

        var response = await Client(app).GetAsync("/invoices");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title.Should().Be(PermissionId.Of<InvoicesModel>().ToString());
    }

    [Fact]
    public async Task ACallerWhoMayRead_GetsTheAnswer_AsInOpenModeWhereEverythingIsGranted()
    {
        await using var app = await Start(granted: true);

        var response = await Client(app).GetAsync("/invoices");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("rows");
    }

    [Fact]
    public async Task TheEndpointsMetadata_NamesTheReadPermission()
    {
        await using var app = await Start(granted: true);

        var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == "/invoices");

        endpoint.Metadata.GetMetadata<RequiresRead>().Should().Be(new RequiresRead(PermissionId.Of<InvoicesModel>()));
    }

    private static async Task<WebApplication> Start(bool granted)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddScoped<IPermissionContext>(_ => new Grants(granted));
        var app = builder.Build();
        app.MapGet("/invoices", () => "rows").RequireRead<InvoicesModel>();
        await app.StartAsync();
        return app;
    }

    private static HttpClient Client(WebApplication app) =>
        new() { BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()) };
}
