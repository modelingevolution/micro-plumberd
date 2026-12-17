using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>Epic 169: the tree is appended at startup only if it differs from the last one, or there is none.</summary>
public class PermissionTreeWriterTests
{
    private readonly IPlumberInstance _plumber = Substitute.For<IPlumberInstance>();
    private readonly PermissionTreeWriter _writer;
    private readonly ServiceProvider _services;

    public PermissionTreeWriterTests()
    {
        var services = new ServiceCollection();
        services.AddTestApp(PermissionTestServices.NoStore);
        services.AddSingleton(_plumber);
        _services = services.BuildServiceProvider();
        _writer = _services.Writer();
    }

    [Fact]
    public async Task WriteIfChanged_NoTreeStored_AppendsTheTreeToTheAppStream()
    {
        StoredTrees();

        await _writer.WriteIfChanged(Tree("Sales"), CancellationToken.None);

        _plumber.Received(1).ReadEventsOfType<PermissionTreeDefined>("PermissionTree-MicroPlumberd.Tests",
            StreamPosition.End, Direction.Backwards, 1, Arg.Any<CancellationToken>());
        await _plumber.Received(1).AppendEvent(Arg.Is<PermissionTreeDefined>(t => t.IsSameTreeAs(Tree("Sales"))),
            "MicroPlumberd.Tests", null, null, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WriteIfChanged_SameTreeStored_AppendsNothing()
    {
        StoredTrees(Tree("Sales"));

        await _writer.WriteIfChanged(Tree("Sales"), CancellationToken.None);

        await _plumber.DidNotReceiveWithAnyArgs().AppendEvent(default!);
    }

    [Fact]
    public async Task WriteIfChanged_DifferentTreeStored_AppendsTheNewTree()
    {
        StoredTrees(Tree("Sales"));

        await _writer.WriteIfChanged(Tree("Purchases"), CancellationToken.None);

        await _plumber.Received(1).AppendEvent(Arg.Is<PermissionTreeDefined>(t => t.IsSameTreeAs(Tree("Purchases"))),
            "MicroPlumberd.Tests", null, null, null, Arg.Any<CancellationToken>());
    }

    private void StoredTrees(params PermissionTreeDefined[] trees) =>
        _plumber.ReadEventsOfType<PermissionTreeDefined>(Arg.Any<string?>(), Arg.Any<StreamPosition?>(), Arg.Any<Direction?>(),
                Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(_ => Read(trees));

    private static async IAsyncEnumerable<(PermissionTreeDefined, Metadata)> Read(PermissionTreeDefined[] trees)
    {
        foreach (var t in trees) yield return (t, default!);
        await Task.CompletedTask;
    }

    private static PermissionTreeDefined Tree(string group) => new()
    {
        Groups = [new PermissionGroupNode { Group = new PermissionGroupId(group), Groups = [], Permissions = [] }],
        Permissions = []
    };
}
