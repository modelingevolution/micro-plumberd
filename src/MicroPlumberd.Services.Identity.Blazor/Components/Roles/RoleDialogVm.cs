using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>
/// What the three role dialogs share: whether the dialog is asking, the role it was opened for, and the sending of its
/// command to that role on the circuit's bus. The view draws the dialog.
/// </summary>
public abstract class RoleDialogVm(ICommandBus bus, IPermissionContext permissions) : INotifyPropertyChanged, IUiCommandInvoker
{
    private bool _asking;

    /// <summary>True while the dialog is shown.</summary>
    public bool Asking { get => _asking; set => Set(ref _asking, value); }

    /// <summary>The role the dialog was opened for; its command is sent to it.</summary>
    private protected RoleIdentifier Role { get; set; }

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
