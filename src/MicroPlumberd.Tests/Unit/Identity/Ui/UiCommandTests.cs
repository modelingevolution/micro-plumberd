using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using MicroPlumberd;
using MicroPlumberd.Tests.Unit.Identity.Ui.Fakes;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using Xunit;

namespace MicroPlumberd.Tests.Unit.Identity.Ui;

/// <summary>The UI command object (owner 2026-12-12T20:20:13Z / 20:30:08Z): sends the command object, in flight disables it, a declared fault is held typed.</summary>
public sealed class UiCommandTests
{
    private sealed record DoIt(int N);
    private sealed record NotFound(string What);
    private sealed record NotAllowed(int Code);
    private sealed record Third;
    private sealed record Fourth;
    private sealed record Fifth;

    /// <summary>The screen's invoker over the shared spy bus; <see cref="Gate"/> holds the send in flight until the test opens it.</summary>
    private sealed class Invoker(SpyCommandBus bus) : IUiCommandInvoker
    {
        public IPermissionContext Permissions => FixedPermissions.All;

        public static readonly Guid Recipient = Guid.NewGuid();
        public TaskCompletionSource? Gate { get; set; }

        /// <summary>As an invoker that did not complete the send and said why itself (a gone program, a failed save).</summary>
        public bool Swallows { get; set; }

        public async Task<bool> SendAsync<TCommand>(TCommand command) where TCommand : notnull
        {
            if (Gate is { } gate) await gate.Task;
            if (Swallows) return false;
            await bus.SendAsync(Recipient, command);
            return true;
        }
    }

    private readonly SpyCommandBus _bus = new();

    [Fact]
    public async Task Execute_sends_the_command_object_on_the_bus()
    {
        var move = new Invoker(_bus).Create<DoIt, NotFound>();

        await move.ExecuteAsync(new DoIt(7));

        _bus.Sent.Should().ContainSingle().Which.Should().Be((Invoker.Recipient, (object)new DoIt(7)));
    }

    [Fact]
    public async Task IsExecuting_is_true_while_the_send_is_in_flight_and_false_after()
    {
        var invoker = new Invoker(_bus) { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var move = invoker.Create<DoIt, NotFound>();

        var pressed = move.ExecuteAsync(new DoIt(1));
        move.IsExecuting.Should().BeTrue();
        move.CanExecute.Should().BeFalse("the control bound to it is disabled while its command is in flight");

        invoker.Gate.SetResult();
        await pressed;
        move.IsExecuting.Should().BeFalse();
        move.CanExecute.Should().BeTrue();
    }

    [Fact]
    public async Task A_second_Execute_while_in_flight_sends_nothing()
    {
        var invoker = new Invoker(_bus) { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var move = invoker.Create<DoIt, NotFound>();

        var first = move.ExecuteAsync(new DoIt(1));
        await move.ExecuteAsync(new DoIt(2));
        invoker.Gate.SetResult();
        await first;

        _bus.Sent.Should().ContainSingle().Which.Command.Should().Be(new DoIt(1));
    }

    [Fact]
    public async Task A_declared_fault_is_held_typed_and_nothing_is_thrown()
    {
        _bus.Throws = () => new FaultException<NotFound>("refused", new NotFound("block 3"), 410);
        var move = new Invoker(_bus).Create<DoIt, NotFound>();

        var press = () => move.ExecuteAsync(new DoIt(1));

        await press.Should().NotThrowAsync();
        move.Fault.Should().Be(new NotFound("block 3"));
        move.CurrentFault.Should().Be(new NotFound("block 3"));
        move.IsExecuting.Should().BeFalse();
    }

    [Fact]
    public async Task The_next_press_clears_the_held_fault()
    {
        _bus.Throws = () => new FaultException<NotFound>("refused", new NotFound("x"), 410);
        var move = new Invoker(_bus).Create<DoIt, NotFound>();
        await move.ExecuteAsync(new DoIt(1));

        _bus.Throws = null;
        await move.ExecuteAsync(new DoIt(2));

        move.Fault.Should().BeNull();
        move.CurrentFault.Should().BeNull();
    }

    [Fact]
    public async Task A_typed_fault_lands_in_its_own_slot_and_the_other_slots_stay_empty()
    {
        _bus.Throws = () => new FaultException<NotAllowed>("refused", new NotAllowed(4), 422);
        var move = new Invoker(_bus).Create<DoIt, NotFound, NotAllowed>();

        await move.ExecuteAsync(new DoIt(1));

        move.Fault1.Should().BeNull();
        move.Fault2.Should().Be(new NotAllowed(4));
        move.CurrentFault.Should().Be(new NotAllowed(4));
    }

    [Fact]
    public async Task A_validation_refusal_is_held_as_its_result()
    {
        _bus.Throws = () => new ValidationException(new ValidationResult("Delta must be 1 or -1."), null, null);
        var move = new Invoker(_bus).Create<DoIt, NotFound>();

        await move.ExecuteAsync(new DoIt(1));

        move.Invalid!.ErrorMessage.Should().Be("Delta must be 1 or -1.");
        move.Fault.Should().BeNull();
    }

    /// <summary>Laptop D30: the press answers true ONLY when the handler returned with no refusal; no caller infers success from an absent fault.</summary>
    [Fact]
    public async Task Execute_answers_true_only_when_the_handler_returned_with_no_refusal()
    {
        var invoker = new Invoker(_bus);
        var move = invoker.Create<DoIt, NotFound>();

        (await move.ExecuteAsync(new DoIt(1))).Should().BeTrue();

        _bus.Throws = () => new FaultException<NotFound>("refused", new NotFound("x"), 410);
        (await move.ExecuteAsync(new DoIt(2))).Should().BeFalse("refused: the fault is held");

        _bus.Throws = () => new ValidationException(new ValidationResult("bad"), null, null);
        (await move.ExecuteAsync(new DoIt(3))).Should().BeFalse("invalid");

        _bus.Throws = null;
        invoker.Swallows = true;
        (await move.ExecuteAsync(new DoIt(4))).Should().BeFalse("the invoker did not complete it and said why itself");
        move.Fault.Should().BeNull();
        move.Invalid.Should().BeNull();
    }

    [Fact]
    public async Task A_press_while_in_flight_answers_false_and_the_first_answers_for_itself()
    {
        var invoker = new Invoker(_bus) { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var move = invoker.Create<DoIt, NotFound>();
        var first = move.ExecuteAsync(new DoIt(1));

        (await move.ExecuteAsync(new DoIt(2))).Should().BeFalse("it sent nothing");

        invoker.Gate.SetResult();
        (await first).Should().BeTrue();
    }

    [Fact]
    public void The_invoker_creates_every_arity_up_to_five_faults()
    {
        var invoker = new Invoker(_bus);

        invoker.Create<DoIt, NotFound, NotAllowed, Third>().Fault3.Should().BeNull();
        invoker.Create<DoIt, NotFound, NotAllowed, Third, Fourth>().Fault4.Should().BeNull();
        invoker.Create<DoIt, NotFound, NotAllowed, Third, Fourth, Fifth>().Fault5.Should().BeNull();
    }
}
