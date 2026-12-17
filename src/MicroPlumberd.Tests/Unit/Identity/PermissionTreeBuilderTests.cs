using FluentAssertions;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Tests.App.Domain;
using MicroPlumberd.Tests.App.Srv;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>Epic 169 happy path 1: discovery of commands and read models + permissions.yaml = the tree.</summary>
public class PermissionTreeBuilderTests
{
    [Fact]
    public void BuildTree_RegisteredHandlersAndYaml_GroupsInFileOrderAndUnplacedAtRoot()
    {
        var services = new ServiceCollection();
        services.AddTestApp(PermissionTestServices.NoStore);
        using var sp = services.BuildServiceProvider();

        var tree = sp.Writer().BuildTree();

        tree.Groups.Select(g => g.Group.Value).Should().Equal("Domain", "Empty");
        var foo = tree.Groups[0].Groups.Should().ContainSingle().Subject;
        foo.Group.Should().Be(new PermissionGroupId("Domain.Foo"));
        foo.Permissions.Should().Equal(
            new PermissionNode { Permission = PermissionId.Of<FooModel>(), Kind = PermissionKind.Read },
            new PermissionNode { Permission = PermissionId.Of<CreateBoo>(), Kind = PermissionKind.Write });
        tree.Groups[1].Groups.Should().BeEmpty();
        tree.Groups[1].Permissions.Should().BeEmpty();

        tree.Permissions.Should().Contain(new PermissionNode { Permission = PermissionId.Of<ValidateBoo>(), Kind = PermissionKind.Write })
            .And.Contain(new PermissionNode { Permission = PermissionId.Of<RefineBoo>(), Kind = PermissionKind.Write })
            .And.Contain(new PermissionNode { Permission = PermissionId.Of<PermissionTreeModel>(), Kind = PermissionKind.Read });
        tree.Permissions.Select(p => p.Permission).Should()
            .NotContain(PermissionId.Of<FooModel>()).And.NotContain(PermissionId.Of<CreateBoo>());
    }
}
