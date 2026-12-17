using Bunit;
using FluentAssertions;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Tests.Unit.Identity.Ui.Fakes;
using MudBlazor;
using MudBlazor.Services;
using Xunit;

namespace MicroPlumberd.Tests.Unit.Identity.Ui;

/// <summary>Epic 169 README § "Commands: ReactiveCommand.IsAccessible": the invoker attaches the access of the command type;
/// CanExecute = accessible and not in flight; a command the role lacks is a disabled button.</summary>
public sealed class UiCommandAccessTests : IDisposable
{
    private sealed record DoIt;
    private sealed record Refused;

    /// <summary>A user who holds only <see cref="DoIt"/>'s permission.</summary>
    private sealed class OnlyDoIt : IPermissionContext
    {
        public List<PermissionId> Asked { get; } = [];

        public Access For(PermissionId permission)
        {
            Asked.Add(permission);
            return new(permission == PermissionId.Of<DoIt>());
        }
    }

    private sealed class Invoker(IPermissionContext permissions) : IUiCommandInvoker
    {
        public IPermissionContext Permissions => permissions;
        public Task<bool> SendAsync<TCommand>(TCommand command) where TCommand : notnull => Task.FromResult(true);
    }

    private readonly TestContext _ctx = new();

    public UiCommandAccessTests()
    {
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddMudServices();
    }

    public void Dispose() => _ctx.Dispose();

    private static ComponentParameter[] Splatted(IReadOnlyDictionary<string, object> attributes) =>
        [.. attributes.Select(a => ComponentParameter.CreateParameter(a.Key, a.Value))];

    [Fact]
    public void The_invoker_attaches_the_access_of_the_command_type()
    {
        var permissions = new OnlyDoIt();
        var invoker = new Invoker(permissions);

        invoker.Create<DoIt, Refused>().IsAccessible.IsGranted.Should().BeTrue();
        invoker.Create<Refused, DoIt>().IsAccessible.IsGranted.Should().BeFalse();
        permissions.Asked.Should().Equal(PermissionId.Of<DoIt>(), PermissionId.Of<Refused>());
    }

    [Fact]
    public void A_command_the_user_may_not_send_cannot_execute_and_its_button_is_disabled()
    {
        var command = new Invoker(FixedPermissions.None).Create<DoIt, Refused>();

        command.CanExecute.Should().BeFalse();
        var button = _ctx.RenderComponent<MudButton>(Splatted(command.Bind(() => Task.CompletedTask)));
        button.Find("button").HasAttribute("disabled").Should().BeTrue();
    }

    [Fact]
    public void A_command_the_user_may_send_is_an_enabled_button()
    {
        var command = new Invoker(FixedPermissions.All).Create<DoIt, Refused>();

        command.CanExecute.Should().BeTrue();
        _ctx.RenderComponent<MudButton>(Splatted(command.Bind(() => Task.CompletedTask)))
            .Find("button").HasAttribute("disabled").Should().BeFalse();
    }
}
