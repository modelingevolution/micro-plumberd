using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.Roles;
using Microsoft.Extensions.Localization;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>The Add Role dialog: the name typed and the command that adds the role under an id minted when the dialog opens.</summary>
public sealed class AddRoleVm : RoleDialogVm
{
    private string _name = string.Empty;

    /// <summary>Creates the closed dialog.</summary>
    public AddRoleVm(ICommandBus bus, IPermissionContext permissions, IStringLocalizer<RoleRefusals> refusals)
        : base(bus, permissions, refusals) =>
        Create = this.Create<CreateRole, RoleRefused>();

    /// <summary>The name typed.</summary>
    public string Name { get => _name; set => Set(ref _name, value); }

    /// <summary>Adds the role; holds the refusal or the missing name.</summary>
    public UiCommand<CreateRole, RoleRefused> Create { get; private set; }

    private protected override UiCommand<RoleRefused> Command => Create;

    /// <summary>Opens the dialog empty, for a new role id (kept for every retry of this dialog).</summary>
    public void Open()
    {
        Role = RoleIdentifier.New();
        Create = this.Create<CreateRole, RoleRefused>();
        _name = string.Empty;
        Asking = true;
        Raise();
    }

    /// <summary>Sends the name; the dialog closes when the role is added.</summary>
    public async Task Confirm()
    {
        if (await Create.ExecuteAsync(new CreateRole { Name = Name })) Asking = false;
    }
}
