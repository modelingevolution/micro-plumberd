using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.Roles;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>The Add Role dialog: the name typed and the command that adds the role under an id minted when the dialog opens.</summary>
public sealed class AddRoleVm(ICommandBus bus, IPermissionContext permissions) : RoleDialogVm
{
    private string _name = string.Empty;

    /// <summary>The name typed.</summary>
    public string Name { get => _name; set => Set(ref _name, value); }

    /// <summary>Adds the role; holds Identity's refusal or the missing name.</summary>
    public UiCommand<CreateRole, RoleRefused> Create { get; private set; } = Commands(bus, permissions, RoleIdentifier.New());

    /// <summary>Opens the dialog empty, for a new role id (kept for every retry of this dialog).</summary>
    public void Open()
    {
        Create = Commands(bus, permissions, RoleIdentifier.New());
        _name = string.Empty;
        Asking = true;
        Raise();
    }

    /// <summary>Sends the name; the dialog closes when the role is added.</summary>
    public async Task Confirm()
    {
        if (await Create.ExecuteAsync(new CreateRole { Name = Name })) Asking = false;
    }

    private static UiCommand<CreateRole, RoleRefused> Commands(ICommandBus bus, IPermissionContext permissions, RoleIdentifier role) =>
        new RecipientCommandInvoker(bus, permissions, role).Create<CreateRole, RoleRefused>();
}
