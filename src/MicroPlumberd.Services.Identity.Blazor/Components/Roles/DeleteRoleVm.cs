using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.Roles;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>The Delete Role dialog: the role it asks about and the command that deletes it.</summary>
public sealed class DeleteRoleVm(ICommandBus bus, IPermissionContext permissions) : RoleDialogVm
{
    /// <summary>The name of the role asked about.</summary>
    public string RoleName { get; private set; } = string.Empty;

    /// <summary>Deletes the role the dialog was opened for.</summary>
    public UiCommand<DeleteRole, RoleRefused> Delete { get; private set; } =
        new RecipientCommandInvoker(bus, permissions, RoleIdentifier.New()).Create<DeleteRole, RoleRefused>();

    /// <summary>Opens the dialog for <paramref name="role"/>.</summary>
    public void Open(Role role)
    {
        Delete = new RecipientCommandInvoker(bus, permissions, RoleIdentifier.Parse(role.Id)).Create<DeleteRole, RoleRefused>();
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
