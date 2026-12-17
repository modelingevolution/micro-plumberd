using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Navigation;

/// <summary>
/// A nav entry: its path and the permission group it shows (<c>/invoices</c> → <c>Sales.Invoices</c>). Registered with
/// <c>AddNavEntry</c>; the router and the menu ask the same entries (epic 169 README § "Pages: the router decides").
/// </summary>
internal sealed record NavEntry(string Path, PermissionGroupId Group)
{
    /// <summary>The path without its slashes: what an address is compared with.</summary>
    public string Trimmed => Path.Trim('/');

    /// <summary>
    /// True when <paramref name="address"/> starts with this entry's path (<c>/invoices/detail/42</c> belongs to
    /// <c>/invoices</c>), both without their slashes; case-insensitive like Blazor's routes. The address is decoded
    /// first, as the router decodes it: <c>/%6Aobs</c> opens the <c>/jobs</c> page (observed 2026-12-17, in a circuit).
    /// </summary>
    public bool Holds(string address) =>
        Uri.UnescapeDataString(address).Trim('/').StartsWith(Trimmed, StringComparison.OrdinalIgnoreCase);
}
