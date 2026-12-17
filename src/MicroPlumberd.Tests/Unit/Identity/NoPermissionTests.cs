using FluentAssertions;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>Owner ruling 2026-12-17: processors and sagas are not permissions; <see cref="NoPermissionAttribute"/> leaves them out of the tree.</summary>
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
    [NoPermission] private class MarkedSaga;
    private sealed class DerivedSaga : MarkedSaga;
    private sealed class UnplacedModel;
    [NoPermission] private sealed record MarkedCommand;

    [Fact]
    public void AnEventHandlerMarkedNoPermission_IsNotInTheTree_EvenWhereTheYamlStillPlacesIt()
    {
        var tree = PermissionTreeBuilder.Build([], [typeof(MarkedProcessor), typeof(WorkModel)], new StringReader(Yaml));

        tree.Groups.Should().ContainSingle().Which.Permissions.Select(p => p.Permission).Should()
            .Equal(PermissionId.Of<WorkModel>());
        tree.Permissions.Should().BeEmpty();
    }

    [Fact]
    public void AnUnplacedEventHandlerMarkedNoPermission_IsNotAtTheRoot_NorItsSubclass()
    {
        var tree = PermissionTreeBuilder.Build([], [typeof(MarkedSaga), typeof(DerivedSaga), typeof(UnplacedModel)],
            new StringReader("groups: []"));

        tree.Permissions.Select(p => p.Permission).Should().Equal(PermissionId.Of<UnplacedModel>());
    }

    [Fact]
    public void ACommandMarkedNoPermission_StaysAPermission()
    {
        var tree = PermissionTreeBuilder.Build([typeof(MarkedCommand)], [], new StringReader("groups: []"));

        tree.Permissions.Should().Equal(new PermissionNode { Permission = PermissionId.Of<MarkedCommand>(), Kind = PermissionKind.Write });
    }
}
