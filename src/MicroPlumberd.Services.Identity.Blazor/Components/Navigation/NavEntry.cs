using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Navigation;

/// <summary>
/// A nav entry: its path and the permission group it shows (<c>/invoices</c> → <c>Sales.Invoices</c>). Registered with
/// <c>AddNavEntry</c>; the router and the menu ask the same entries (epic 169 README § "Pages: the router decides").
/// </summary>
public sealed record NavEntry(string Path, PermissionGroupId Group)
{
    /// <summary>
    /// True when <paramref name="address"/> is this entry's path or starts with it (<c>/invoices/detail/42</c> belongs
    /// to <c>/invoices</c>). With or without the leading slash, without the query; case-insensitive like Blazor's routes.
    /// </summary>
    public bool Holds(string address)
    {
        var path = PathOf(address);
        var own = PathOf(Path);
        return path.Equals(own, StringComparison.OrdinalIgnoreCase)
               || path.StartsWith(own + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static string PathOf(string address) => address.Split('?', '#')[0].Trim('/');
}
