using System.Text.Json.Serialization;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Identifies a permission group defined in the app's <c>permissions.yaml</c> (for example <c>Sales.Invoices</c>)
/// (epic 169 README § "The hierarchy is a file").
/// </summary>
[JsonConverter(typeof(JsonParsableConverter<PermissionGroupId>))]
public readonly record struct PermissionGroupId : IParsable<PermissionGroupId>
{
    private readonly string? _value;

    /// <summary>Creates a group id.</summary>
    public PermissionGroupId(string value) => _value = value;

    /// <summary>The group id as written in <c>permissions.yaml</c>; empty for <c>default</c>.</summary>
    public string Value => _value ?? string.Empty;

    /// <inheritdoc/>
    public static PermissionGroupId Parse(string s, IFormatProvider? provider = null) => new(s);

    /// <inheritdoc/>
    public static bool TryParse(string? s, IFormatProvider? provider, out PermissionGroupId result)
    {
        result = s is null ? default : new PermissionGroupId(s);
        return s is not null;
    }

    /// <inheritdoc/>
    public bool Equals(PermissionGroupId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    /// <inheritdoc/>
    public override string ToString() => Value;
}
