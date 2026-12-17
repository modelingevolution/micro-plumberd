using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Runtime.CompilerServices;
using MicroPlumberd;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace MicroPlumberd.Services.Identity.Blazor.ViewModels;

/// <summary>
/// Sends one screen's commands: the bus and what every send from that screen shares (its recipient, its stamps). A view-model never holds it for
/// itself; it creates its <see cref="UiCommand{TCommand,TFault}"/>s from it (owner 2026-12-12T20:20:13Z: "a common IUiCommandInvoker").
/// </summary>
public interface IUiCommandInvoker
{
    /// <summary>Sends <paramref name="command"/>. A refusal arrives as the handler's <see cref="FaultException{T}"/>. Returns true when the handler
    /// returned; false when the send did not reach it and the invoker said why itself (laptop D30: no caller infers success from an absent fault).</summary>
    Task<bool> SendAsync<TCommand>(TCommand command) where TCommand : notnull;

    /// <summary>The signed-in user's permissions: every command created from this invoker carries the access of its command type
    /// (epic 169 README § "Commands: ReactiveCommand.IsAccessible").</summary>
    IPermissionContext Permissions { get; }
}

/// <summary>What every <see cref="UiCommand{TCommand,TFault}"/> arity shares: its access, in flight, the refusal it holds, the change notice.</summary>
public abstract class UiCommandBase : INotifyPropertyChanged, IAccessible
{
    private readonly IUiCommandInvoker _invoker;
    private bool _isExecuting;
    private ValidationResult? _invalid;

    private protected UiCommandBase(IUiCommandInvoker invoker, Access access)
    {
        _invoker = invoker ?? throw new ArgumentNullException(nameof(invoker));
        IsAccessible = access;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>True from <c>ExecuteAsync</c> until its send returned or was refused.</summary>
    public bool IsExecuting
    {
        get => _isExecuting;
        private set
        {
            if (_isExecuting == value) return;
            _isExecuting = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanExecute));
        }
    }

    /// <summary>May the signed-in user send this command: read when the command was created (display only; the command bus enforces).</summary>
    public Access IsAccessible { get; }

    /// <summary>The control bound to this command is enabled only when the user may send it (epic 169) and nothing is in flight
    /// (owner 2026-12-12T20:20:13Z: disabled when in flight, by design).</summary>
    public bool CanExecute => IsAccessible.IsGranted && !IsExecuting;

    /// <summary>The command's own DataAnnotations refused it (a <see cref="ValidationException"/> from the bus): its result. Null otherwise.</summary>
    public ValidationResult? Invalid
    {
        get => _invalid;
        private set
        {
            if (Equals(_invalid, value)) return;
            _invalid = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Whichever typed fault slot is set, for the one shared fault component; null after a send that went through.</summary>
    public abstract object? CurrentFault { get; }

    /// <summary>True ONLY when the handler returned with no refusal; false for a refusal (held in the fault slot), an invalid command (held in
    /// <see cref="Invalid"/>), a send the invoker did not complete and said itself, and a press while this command is on its way (laptop D30).</summary>
    private protected async Task<bool> SendAsync(object command)
    {
        if (IsExecuting) return false;   // a press while this command is on its way sends nothing
        IsExecuting = true;
        ClearFaults();
        Invalid = null;
        try
        {
            return await _invoker.SendAsync(command);
        }
        catch (FaultException fault) when (Hold(fault))
        {
            return false;
        }
        catch (ValidationException invalid)
        {
            Invalid = invalid.ValidationResult;
            return false;
        }
        finally
        {
            IsExecuting = false;
        }
    }

    /// <summary>Puts <paramref name="fault"/> in its typed slot; false for a fault this command does not declare.</summary>
    private protected abstract bool Hold(FaultException fault);

    private protected abstract void ClearFaults();

    private protected void Set<T>(ref T? slot, T? value, [CallerMemberName] string? name = null) where T : class
    {
        if (ReferenceEquals(slot, value)) return;
        slot = value;
        OnPropertyChanged(name);
        OnPropertyChanged(nameof(CurrentFault));
    }

    private protected static bool Is<TFault>(FaultException fault, out TFault data) where TFault : class
    {
        if (fault is FaultException<TFault> typed) { data = typed.Data; return true; }
        data = null!;
        return false;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>The observable side of a single-fault command. A shared field can follow the edit and
/// display its typed refusal while its owning feature supplies and sends the command payload.</summary>
public abstract class UiCommand<TFault> : UiCommandBase where TFault : class
{
    private protected UiCommand(IUiCommandInvoker invoker, Access access) : base(invoker, access) { }

    private TFault? _fault;

    public TFault? Fault { get => _fault; private set => Set(ref _fault, value); }

    public override object? CurrentFault => Fault;

    private protected override bool Hold(FaultException fault)
    {
        if (!Is<TFault>(fault, out var f)) return false;
        Fault = f;
        return true;
    }

    private protected override void ClearFaults() => Fault = null;
}

/// <summary>
/// One action of a view-model: sends its <typeparamref name="TCommand"/> object and holds the <typeparamref name="TFault"/> its handler declares
/// (<c>[ThrowsFaultException&lt;TFault&gt;]</c>) when it refuses. Nothing is thrown into the UI (owner 2026-12-12T20:30:08Z: strongly typed).
/// </summary>
public sealed class UiCommand<TCommand, TFault> : UiCommand<TFault> where TCommand : notnull where TFault : class
{
    internal UiCommand(IUiCommandInvoker invoker, Access access) : base(invoker, access) { }

    public Task<bool> ExecuteAsync(TCommand command) => SendAsync(command);
}

/// <inheritdoc cref="UiCommand{TCommand,TFault}"/>
public sealed class UiCommand<TCommand, TFault1, TFault2> : UiCommandBase
    where TCommand : notnull where TFault1 : class where TFault2 : class
{
    private TFault1? _fault1;
    private TFault2? _fault2;

    internal UiCommand(IUiCommandInvoker invoker, Access access) : base(invoker, access) { }

    public TFault1? Fault1 { get => _fault1; private set => Set(ref _fault1, value); }
    public TFault2? Fault2 { get => _fault2; private set => Set(ref _fault2, value); }

    public override object? CurrentFault => (object?)Fault1 ?? Fault2;

    public Task<bool> ExecuteAsync(TCommand command) => SendAsync(command);

    private protected override bool Hold(FaultException fault)
    {
        if (Is<TFault1>(fault, out var f1)) { Fault1 = f1; return true; }
        if (Is<TFault2>(fault, out var f2)) { Fault2 = f2; return true; }
        return false;
    }

    private protected override void ClearFaults() { Fault1 = null; Fault2 = null; }
}

/// <inheritdoc cref="UiCommand{TCommand,TFault}"/>
public sealed class UiCommand<TCommand, TFault1, TFault2, TFault3> : UiCommandBase
    where TCommand : notnull where TFault1 : class where TFault2 : class where TFault3 : class
{
    private TFault1? _fault1;
    private TFault2? _fault2;
    private TFault3? _fault3;

    internal UiCommand(IUiCommandInvoker invoker, Access access) : base(invoker, access) { }

    public TFault1? Fault1 { get => _fault1; private set => Set(ref _fault1, value); }
    public TFault2? Fault2 { get => _fault2; private set => Set(ref _fault2, value); }
    public TFault3? Fault3 { get => _fault3; private set => Set(ref _fault3, value); }

    public override object? CurrentFault => (object?)Fault1 ?? (object?)Fault2 ?? Fault3;

    public Task<bool> ExecuteAsync(TCommand command) => SendAsync(command);

    private protected override bool Hold(FaultException fault)
    {
        if (Is<TFault1>(fault, out var f1)) { Fault1 = f1; return true; }
        if (Is<TFault2>(fault, out var f2)) { Fault2 = f2; return true; }
        if (Is<TFault3>(fault, out var f3)) { Fault3 = f3; return true; }
        return false;
    }

    private protected override void ClearFaults() { Fault1 = null; Fault2 = null; Fault3 = null; }
}

/// <inheritdoc cref="UiCommand{TCommand,TFault}"/>
public sealed class UiCommand<TCommand, TFault1, TFault2, TFault3, TFault4> : UiCommandBase
    where TCommand : notnull where TFault1 : class where TFault2 : class where TFault3 : class where TFault4 : class
{
    private TFault1? _fault1;
    private TFault2? _fault2;
    private TFault3? _fault3;
    private TFault4? _fault4;

    internal UiCommand(IUiCommandInvoker invoker, Access access) : base(invoker, access) { }

    public TFault1? Fault1 { get => _fault1; private set => Set(ref _fault1, value); }
    public TFault2? Fault2 { get => _fault2; private set => Set(ref _fault2, value); }
    public TFault3? Fault3 { get => _fault3; private set => Set(ref _fault3, value); }
    public TFault4? Fault4 { get => _fault4; private set => Set(ref _fault4, value); }

    public override object? CurrentFault => (object?)Fault1 ?? (object?)Fault2 ?? (object?)Fault3 ?? Fault4;

    public Task<bool> ExecuteAsync(TCommand command) => SendAsync(command);

    private protected override bool Hold(FaultException fault)
    {
        if (Is<TFault1>(fault, out var f1)) { Fault1 = f1; return true; }
        if (Is<TFault2>(fault, out var f2)) { Fault2 = f2; return true; }
        if (Is<TFault3>(fault, out var f3)) { Fault3 = f3; return true; }
        if (Is<TFault4>(fault, out var f4)) { Fault4 = f4; return true; }
        return false;
    }

    private protected override void ClearFaults() { Fault1 = null; Fault2 = null; Fault3 = null; Fault4 = null; }
}

/// <inheritdoc cref="UiCommand{TCommand,TFault}"/>
public sealed class UiCommand<TCommand, TFault1, TFault2, TFault3, TFault4, TFault5> : UiCommandBase
    where TCommand : notnull where TFault1 : class where TFault2 : class where TFault3 : class where TFault4 : class where TFault5 : class
{
    private TFault1? _fault1;
    private TFault2? _fault2;
    private TFault3? _fault3;
    private TFault4? _fault4;
    private TFault5? _fault5;

    internal UiCommand(IUiCommandInvoker invoker, Access access) : base(invoker, access) { }

    public TFault1? Fault1 { get => _fault1; private set => Set(ref _fault1, value); }
    public TFault2? Fault2 { get => _fault2; private set => Set(ref _fault2, value); }
    public TFault3? Fault3 { get => _fault3; private set => Set(ref _fault3, value); }
    public TFault4? Fault4 { get => _fault4; private set => Set(ref _fault4, value); }
    public TFault5? Fault5 { get => _fault5; private set => Set(ref _fault5, value); }

    public override object? CurrentFault => (object?)Fault1 ?? (object?)Fault2 ?? (object?)Fault3 ?? (object?)Fault4 ?? Fault5;

    public Task<bool> ExecuteAsync(TCommand command) => SendAsync(command);

    private protected override bool Hold(FaultException fault)
    {
        if (Is<TFault1>(fault, out var f1)) { Fault1 = f1; return true; }
        if (Is<TFault2>(fault, out var f2)) { Fault2 = f2; return true; }
        if (Is<TFault3>(fault, out var f3)) { Fault3 = f3; return true; }
        if (Is<TFault4>(fault, out var f4)) { Fault4 = f4; return true; }
        if (Is<TFault5>(fault, out var f5)) { Fault5 = f5; return true; }
        return false;
    }

    private protected override void ClearFaults() { Fault1 = null; Fault2 = null; Fault3 = null; Fault4 = null; Fault5 = null; }
}

/// <summary>
/// Binds a control to a command (owner 2026-12-12T20:35:00Z): <c>&lt;MudIconButton … @attributes="Vm.Up.Bind(Vm.MoveUp)" /&gt;</c>, or a raw <c>&lt;button&gt;</c>. The control's
/// <c>Disabled</c> follows the command (in flight) or its own <paramref name="disabled"/> condition; its <c>OnClick</c> calls the view-model's method,
/// which executes the typed command. Put <c>@attributes</c> LAST in the tag. The redraw and the fault come from the scope component around it.
/// </summary>
public static class UiCommandBinding
{
    public static IReadOnlyDictionary<string, object> Bind(this UiCommandBase command, Func<Task> execute, bool disabled = false) =>
        BindTo(command, command, execute, disabled);

    /// <summary>A gesture that awaits input before sending must enter its screen's event scope at the initial press.</summary>
    public static IReadOnlyDictionary<string, object> Bind(this UiCommandBase command, IHandleEvent receiver, Func<Task> execute, bool disabled = false) =>
        BindTo(command, receiver, execute, disabled);

    private static IReadOnlyDictionary<string, object> BindTo(UiCommandBase command, object receiver, Func<Task> execute, bool disabled) =>
        new Dictionary<string, object>
        {
            // Lower case: a raw element takes them as its own attributes, and the browser renderer accepts an event attribute only when its name starts
            // with "on"; a component's parameters (MudButton's, the product's Button's OnClick and Disabled) match case-insensitively.
            ["disabled"] = disabled || !command.CanExecute,
            ["onclick"] = EventCallback.Factory.Create<MouseEventArgs>(receiver, execute),
        };
}

/// <summary>The invoker creates each arity with the access of its command type; a view-model holds the result as a property, one per action.</summary>
public static class UiCommandInvokerExtensions
{
    public static UiCommand<TC, TF> Create<TC, TF>(this IUiCommandInvoker invoker)
        where TC : notnull where TF : class => new(invoker, invoker.Permissions.IsAccessible<TC>());

    public static UiCommand<TC, TF1, TF2> Create<TC, TF1, TF2>(this IUiCommandInvoker invoker)
        where TC : notnull where TF1 : class where TF2 : class => new(invoker, invoker.Permissions.IsAccessible<TC>());

    public static UiCommand<TC, TF1, TF2, TF3> Create<TC, TF1, TF2, TF3>(this IUiCommandInvoker invoker)
        where TC : notnull where TF1 : class where TF2 : class where TF3 : class => new(invoker, invoker.Permissions.IsAccessible<TC>());

    public static UiCommand<TC, TF1, TF2, TF3, TF4> Create<TC, TF1, TF2, TF3, TF4>(this IUiCommandInvoker invoker)
        where TC : notnull where TF1 : class where TF2 : class where TF3 : class where TF4 : class => new(invoker, invoker.Permissions.IsAccessible<TC>());

    public static UiCommand<TC, TF1, TF2, TF3, TF4, TF5> Create<TC, TF1, TF2, TF3, TF4, TF5>(this IUiCommandInvoker invoker)
        where TC : notnull where TF1 : class where TF2 : class where TF3 : class where TF4 : class where TF5 : class => new(invoker, invoker.Permissions.IsAccessible<TC>());
}
