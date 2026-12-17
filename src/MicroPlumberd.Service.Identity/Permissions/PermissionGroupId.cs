using System.Text.Json.Serialization;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Identifies a permission group defined in the app's <c>permissions.yaml</c> (for example <c>Sales.Invoices</c>).
/// </summary>
[JsonConverter(typeof(JsonParsableConverter<PermissionGroupId>))]
public readonly record struct PermissionGroupId(string Value) : IParsable<PermissionGroupId>
{
    /// <inheritdoc/>
    public static PermissionGroupId Parse(string s, IFormatProvider? provider = null) => new(s);

    /// <inheritdoc/>
    public static bool TryParse(string? s, IFormatProvider? provider, out PermissionGroupId result)
    {
        result = s is null ? default : new PermissionGroupId(s);
        return s is not null;
    }

    /// <inheritdoc/>
    public override string ToString() => Value;
}
