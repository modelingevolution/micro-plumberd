using MicroPlumberd.Services.Identity.Blazor.Components.Navigation;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPluberd.Examples.Blazor.Identity2.Components.Layout;

/// <summary>
/// The menu entries the signed-in user may open (epic 169 README § "NavMenu: the menu is the permission tree"); read
/// once per circuit, so a role change shows after a reload.
/// </summary>
public sealed class NavMenuVm(INavAccess nav)
{
    public Access Jobs { get; } = nav.For(Program.JobsPath);
    public Access Roles { get; } = nav.For(Program.RolesPath);
}
