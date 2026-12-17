using FluentAssertions;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Unit.Identity;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Integration.Identity;

/// <summary>Epic 169 happy path 1 against a real store: startup writes the tree once, again only when it changed.</summary>
[TestCategory("Integration")]
public class PermissionTreeStoreTests(EventStoreServer eventStore) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    public async Task InitializeAsync() => await eventStore.StartInDocker(inMemory: true);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Startup_AppendsTheTreeOnlyWhenItChanged_AndTheModelShowsTheLastOne()
    {
        await StartAndStop(withFooModel: true);
        await StartAndStop(withFooModel: true);
        using var host = Host(withFooModel: false);
        await host.StartAsync();
        await host.Services.Writer().ExecuteTask!;

        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var stored = new List<PermissionTreeDefined>();
        await foreach (var (tree, _) in plumber.ReadEventsOfType<PermissionTreeDefined>("PermissionTree-MicroPlumberd.Tests"))
            stored.Add(tree);
        stored.Should().HaveCount(2);

        var model = host.Services.GetRequiredService<PermissionTreeModel>();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (model.Tree.Groups.Count == 0 || model.Tree.Groups[0].Groups[0].Permissions.Count != 1)
        {
            DateTime.UtcNow.Should().BeBefore(deadline, "the model folds the last stored tree");
            await Task.Delay(100);
        }
        model.Tree.Groups[0].Groups[0].Permissions.Should().ContainSingle()
            .Which.Permission.Should().Be(PermissionId.Of<CreateBoo>());
        await host.StopAsync();
    }

    private async Task StartAndStop(bool withFooModel)
    {
        using var host = Host(withFooModel);
        await host.StartAsync();
        await host.Services.Writer().ExecuteTask!;
        await host.StopAsync();
    }

    private IHost Host(bool withFooModel) => Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder()
        .ConfigureServices(s => s.AddTestApp(eventStore.GetEventStoreSettings(), withFooModel))
        .Build();
}
