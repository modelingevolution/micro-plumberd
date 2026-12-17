using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.Roles;
using Microsoft.Extensions.Localization;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>
/// What the three role dialogs share: whether the dialog is asking, the role it was opened for, the sending of its
/// command to that role on the circuit's bus, and the words of its command's refusal. The view draws the dialog.
/// </summary>
public abstract class RoleDialogVm(ICommandBus bus, IPermissionContext permissions, IStringLocalizer<RoleRefusals> refusals)
    : INotifyPropertyChanged, IUiCommandInvoker
{
    private bool _asking;

    /// <summary>True while the dialog is shown.</summary>
    public bool Asking { get => _asking; set => Set(ref _asking, value); }

    /// <summary>The role the dialog was opened for; its command is sent to it.</summary>
    private protected RoleIdentifier Role { get; set; }

    /// <summary>What the dialog's command was refused for, in the user's words: the refusal's codes, else the invalid field.</summary>
    public string? Error => Command.Fault is { } refused ? RoleRefusals.Of(refusals, refused) : Command.Invalid?.ErrorMessage;

    /// <summary>The command the dialog sends.</summary>
    private protected abstract UiCommand<RoleRefused> Command { get; }

    /// <summary>Closes the dialog without sending.</summary>
    public void Cancel() => Asking = false;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    IPermissionContext IUiCommandInvoker.Permissions => permissions;

    async Task<bool> IUiCommandInvoker.SendAsync<TCommand>(TCommand command)
    {
        await bus.SendAsync(Role, command);
        return true;
    }

    private protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }

    private protected void Raise(string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
