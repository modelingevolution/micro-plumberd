using Bunit;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using MicroPlumberd.Tests.Unit.Identity.Ui.Fakes;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MudBlazor;
using MudBlazor.Services;
using Xunit;

namespace MicroPlumberd.Tests.Unit.Identity.Ui;

/// <summary>Owner 2026-12-12T20:35:00Z: a MudBlazor control is bound to a command by splatting <c>Bind</c>'s attributes; its OnClick is an
/// <c>EventCallback&lt;MouseEventArgs&gt;</c>, so the attributes must carry that type on MudIconButton and MudButton alike.</summary>
public sealed class UiCommandBindingTests : IDisposable
{
    private sealed record DoIt;
    private sealed record Refused(string Why);

    private sealed class HeldInvoker(SpyCommandBus bus) : IUiCommandInvoker
    {
        public IPermissionContext Permissions => FixedPermissions.All;

        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<bool> SendAsync<TCommand>(TCommand command) where TCommand : notnull
        {
            await Gate.Task;
            await bus.SendAsync(Guid.Empty, command);
            return true;
        }
    }

    private readonly TestContext _ctx = new();
    private readonly SpyCommandBus _bus = new();

    public UiCommandBindingTests()
    {
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddMudServices();
    }

    public void Dispose() => _ctx.Dispose();

    private static ComponentParameter[] Splatted(IReadOnlyDictionary<string, object> attributes) =>
        [.. attributes.Select(a => ComponentParameter.CreateParameter(a.Key, a.Value))];

    [Fact]
    public async Task A_bound_MudIconButton_is_disabled_while_in_flight_enabled_after_and_one_click_sends_once()
    {
        var invoker = new HeldInvoker(_bus);
        var command = invoker.Create<DoIt, Refused>();
        var calls = 0;
        Task Press() { calls++; return command.ExecuteAsync(new DoIt()); }

        var button = _ctx.RenderComponent<MudIconButton>(Splatted(command.Bind(Press)));
        await button.InvokeAsync(() => button.Find("button").Click());

        command.IsExecuting.Should().BeTrue();
        button.SetParametersAndRender(Splatted(command.Bind(Press)));
        button.Find("button").HasAttribute("disabled").Should().BeTrue();

        invoker.Gate.SetResult();
        button.WaitForAssertion(() => command.IsExecuting.Should().BeFalse());
        button.SetParametersAndRender(Splatted(command.Bind(Press)));
        button.Find("button").HasAttribute("disabled").Should().BeFalse();
        calls.Should().Be(1);
        _bus.Sent.Should().ContainSingle();
    }

    [Fact]
    public void A_MudButton_takes_the_same_attributes()
    {
        var command = new HeldInvoker(_bus).Create<DoIt, Refused>();

        var button = _ctx.RenderComponent<MudButton>(Splatted(command.Bind(() => command.ExecuteAsync(new DoIt()), disabled: true)));

        button.Find("button").HasAttribute("disabled").Should().BeTrue("the control's own condition is the bool beside the command's state");
    }

    [Fact]
    public void Bind_names_its_attributes_as_a_raw_element_needs_them_lower_case_and_the_event_starting_with_on()
    {
        var command = new HeldInvoker(_bus).Create<DoIt, Refused>();

        command.Bind(() => command.ExecuteAsync(new DoIt())).Keys.Should().BeEquivalentTo(["disabled", "onclick"],
            "Blazor's browser renderer refuses an element's event attribute whose name does not start with lower-case \"on\"");
    }

    [Fact]
    public async Task A_bound_raw_button_clicks_once_and_is_disabled_while_in_flight()
    {
        var invoker = new HeldInvoker(_bus);
        var command = invoker.Create<DoIt, Refused>();
        var calls = 0;
        Task Press() { calls++; return command.ExecuteAsync(new DoIt()); }
        RenderFragment Raw() => b =>
        {
            b.OpenElement(0, "button");
            b.AddAttribute(1, "type", "button");
            b.AddMultipleAttributes(2, command.Bind(Press));
            b.AddContent(3, "Go");
            b.CloseElement();
        };

        var cut = _ctx.Render(Raw());
        await cut.InvokeAsync(() => cut.Find("button").Click());

        command.IsExecuting.Should().BeTrue();
        cut = _ctx.Render(Raw());
        cut.Find("button").HasAttribute("disabled").Should().BeTrue();

        invoker.Gate.SetResult();
        cut.WaitForAssertion(() => command.IsExecuting.Should().BeFalse());
        _ctx.Render(Raw()).Find("button").HasAttribute("disabled").Should().BeFalse();
        calls.Should().Be(1);
        _bus.Sent.Should().ContainSingle();
    }
}
