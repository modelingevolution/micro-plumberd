using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.Roles;
using Microsoft.Extensions.Localization;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>The Delete Role dialog: the role it asks about and the command that deletes it.</summary>
public sealed class DeleteRoleVm : RoleDialogVm
{
    /// <summary>Creates the closed dialog.</summary>
    public DeleteRoleVm(ICommandBus bus, IPermissionContext permissions, IStringLocalizer<RoleRefusals> refusals)
        : base(bus, permissions, refusals) =>
        Delete = this.Create<DeleteRole, RoleRefused>();

    /// <summary>The name of the role asked about.</summary>
    public string RoleName { get; private set; } = string.Empty;

    /// <summary>Deletes the role the dialog was opened for.</summary>
    public UiCommand<DeleteRole, RoleRefused> Delete { get; private set; }

    private protected override UiCommand<RoleRefused> Command => Delete;

    /// <summary>Opens the dialog for <paramref name="role"/>.</summary>
    public void Open(Role role)
    {
        Role = RoleIdentifier.Parse(role.Id);
        Delete = this.Create<DeleteRole, RoleRefused>();
        RoleName = role.Name ?? string.Empty;
        Asking = true;
        Raise();
    }

    /// <summary>Deletes; the dialog closes when the role is deleted.</summary>
    public async Task Confirm()
    {
        if (await Delete.ExecuteAsync(new DeleteRole())) Asking = false;
    }
}
