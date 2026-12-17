using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>What the three role dialogs share: whether the dialog is asking, and its change notice. The view draws the dialog.</summary>
public abstract class RoleDialogVm : INotifyPropertyChanged
{
    private bool _asking;

    /// <summary>True while the dialog is shown.</summary>
    public bool Asking { get => _asking; set => Set(ref _asking, value); }

    /// <summary>Closes the dialog without sending.</summary>
    public void Cancel() => Asking = false;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    private protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(name);
    }

    private protected void Raise(string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
