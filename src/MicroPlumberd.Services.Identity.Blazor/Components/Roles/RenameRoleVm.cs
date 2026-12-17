using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.Roles;
using Microsoft.Extensions.Localization;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>The Edit Role dialog: the new name of the role it was opened for.</summary>
public sealed class RenameRoleVm : RoleDialogVm
{
    private string _name = string.Empty;

    /// <summary>Creates the closed dialog.</summary>
    public RenameRoleVm(ICommandBus bus, IPermissionContext permissions, IStringLocalizer<RoleRefusals> refusals)
        : base(bus, permissions, refusals) =>
        Save = this.Create<RenameRole, RoleRefused>();

    /// <summary>The name typed; starts as the role's name.</summary>
    public string Name { get => _name; set => Set(ref _name, value); }

    /// <summary>Renames the role the dialog was opened for.</summary>
    public UiCommand<RenameRole, RoleRefused> Save { get; private set; }

    private protected override UiCommand<RoleRefused> Command => Save;

    /// <summary>Opens the dialog for <paramref name="role"/>.</summary>
    public void Open(Role role)
    {
        Role = RoleIdentifier.Parse(role.Id);
        Save = this.Create<RenameRole, RoleRefused>();
        _name = role.Name ?? string.Empty;
        Asking = true;
        Raise();
    }

    /// <summary>Sends the new name; the dialog closes when the rename is stored.</summary>
    public async Task Confirm()
    {
        if (await Save.ExecuteAsync(new RenameRole { Name = Name })) Asking = false;
    }
}
