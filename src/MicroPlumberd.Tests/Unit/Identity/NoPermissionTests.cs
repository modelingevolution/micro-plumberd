using FluentAssertions;
using MicroPlumberd.Services.Cron;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>Processors and sagas are not permissions: <see cref="NoPermissionAttribute"/> leaves them out of the tree.</summary>
public class NoPermissionTests
{
    private const string Yaml = """
        groups:
          - id: Work
            permissions:
              - MicroPlumberd.Tests.Unit.Identity.NoPermissionTests+MarkedProcessor
              - MicroPlumberd.Tests.Unit.Identity.NoPermissionTests+WorkModel
        """;

    [NoPermission] private sealed class MarkedProcessor;
    private sealed class WorkModel;
    [NoPermission] private sealed class MarkedSaga;
    private sealed class UnplacedModel;

    [Fact]
    public void AnEventHandlerMarkedNoPermission_IsNotInTheTree_EvenWhereTheYamlStillPlacesIt()
    {
        var tree = PermissionTreeBuilder.Build([], [typeof(MarkedProcessor), typeof(WorkModel)], new StringReader(Yaml));

        tree.Groups.Should().ContainSingle().Which.Permissions.Select(p => p.Permission).Should()
            .Equal(PermissionId.Of<WorkModel>());
        tree.Permissions.Should().BeEmpty();
    }

    [Fact]
    public void AnUnplacedEventHandlerMarkedNoPermission_IsNotAtTheRoot()
    {
        var tree = PermissionTreeBuilder.Build([], [typeof(MarkedSaga), typeof(UnplacedModel)],
            new StringReader("groups: []"));

        tree.Permissions.Select(p => p.Permission).Should().Equal(PermissionId.Of<UnplacedModel>());
    }

    [Fact]
    public void AnAppUsingCron_HasCronsReadModelInItsTree_ButNotItsProcessor()
    {
        var services = new ServiceCollection();
        services.AddTestApp(PermissionTestServices.NoStore);
        services.AddCron();
        using var sp = services.BuildServiceProvider();

        var tree = sp.GetRequiredService<AppPermissionTree>().Build();

        tree.Permissions.Select(p => p.Permission).Should().Contain(PermissionId.Of<JobDefinitionModel>())
            .And.NotContain(PermissionId.Of<JobExecutionProcessor>());
    }
}
