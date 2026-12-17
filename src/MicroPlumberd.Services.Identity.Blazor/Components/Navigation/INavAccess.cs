using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Navigation;

/// <summary>
/// May the signed-in user open an address, and so see its nav entry (epic 169 README § "NavMenu: the menu is the
/// permission tree"). One rule for the router and the menu.
/// </summary>
public interface INavAccess
{
    /// <summary>
    /// Granted when the user holds at least one permission, read or write, at any depth under the group of the nav entry
    /// that holds <paramref name="address"/>; granted when no nav entry holds it.
    /// </summary>
    Access For(string address);
}
