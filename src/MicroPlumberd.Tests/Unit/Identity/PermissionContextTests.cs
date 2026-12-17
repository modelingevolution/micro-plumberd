using System.Text.Json;
using FluentAssertions;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>The scope's <see cref="IPermissionContext"/> (epic 169 README § "The UI: MVVM"): the signed-in user's access, from the
/// product's registrations (<c>AddPlumberdIdentity</c> with the app's user callback, <c>AddPermissionTree</c>).</summary>
public sealed class PermissionContextTests : IDisposable
{
    private static readonly PermissionId StartWorkflow = new("App.StartWorkflow");
    private static readonly PermissionId JobsModel = new("App.JobsModel");

    private readonly UserIdentifier _clerk = new(Guid.NewGuid());
    private readonly RoleIdentifier _role = RoleIdentifier.New();
    private readonly ServiceProvider _services;
    private string? _signedIn;

    public PermissionContextTests()
    {
        var services = new ServiceCollection();
        services.AddTestApp(PermissionTestServices.NoStore);
        services.AddPlumberdIdentity((_, _) => Task.FromResult(_signedIn!), _ => new ValueTask<Flow>(Flow.Component));
        _services = services.BuildServiceProvider();
        Fold($"Authorization-{_clerk}", new RoleAdded { RoleId = _role });
        Fold($"Role-{_role}", new PermissionGranted { Permission = StartWorkflow });
    }

    [Fact]
    public void TheSignedInUser_HasWhatTheRolesHold_AndNothingElse()
    {
        _signedIn = _clerk.ToString();
        var permissions = Context();

        permissions.For(StartWorkflow).IsGranted.Should().BeTrue();
        permissions.For(JobsModel).IsGranted.Should().BeFalse();
    }

    [Fact]
    public void AScopeWithoutASignedInUser_HoldsNothing()
    {
        _signedIn = null;

        Context().For(StartWorkflow).IsGranted.Should().BeFalse();
    }

    [Fact]
    public void ARoleChange_IsSeenByTheNextAsk()
    {
        _signedIn = _clerk.ToString();
        var permissions = Context();
        permissions.For(JobsModel).IsGranted.Should().BeFalse();

        Fold($"Role-{_role}", new PermissionGranted { Permission = JobsModel });

        permissions.For(JobsModel).IsGranted.Should().BeTrue();
    }

    private IPermissionContext Context() => _services.CreateScope().ServiceProvider.GetRequiredService<IPermissionContext>();

    private void Fold(string stream, object ev) =>
        ((IEventHandler)_services.GetRequiredService<EffectivePermissionsModel>())
            .Handle(new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, stream, JsonDocument.Parse("{}").RootElement), ev)
            .GetAwaiter().GetResult();

    public void Dispose() => _services.Dispose();
}
