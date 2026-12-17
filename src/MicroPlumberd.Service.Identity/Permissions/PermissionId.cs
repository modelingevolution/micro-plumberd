using System.Text.Json.Serialization;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Identifies a permission: the full .NET name of a command type (Write) or a read model type (Read)
/// (epic 169 README § "Permissions are discovered from the app's own types").
/// </summary>
[JsonConverter(typeof(JsonParsableConverter<PermissionId>))]
public readonly record struct PermissionId : IParsable<PermissionId>
{
    private readonly string? _value;

    /// <summary>Creates a permission id from a full type name.</summary>
    public PermissionId(string value) => _value = value;

    /// <summary>The full .NET name of the type; empty for <c>default</c>.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>The permission of a command or read model type.</summary>
    public static PermissionId Of<T>() => Of(typeof(T));

    /// <summary>The permission of a command or read model type.</summary>
    public static PermissionId Of(Type type) => new(type.FullName!);

    /// <inheritdoc/>
    public static PermissionId Parse(string s, IFormatProvider? provider = null) => new(s);

    /// <inheritdoc/>
    public static bool TryParse(string? s, IFormatProvider? provider, out PermissionId result)
    {
        result = s is null ? default : new PermissionId(s);
        return s is not null;
    }

    /// <inheritdoc/>
    public bool Equals(PermissionId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    /// <inheritdoc/>
    public override string ToString() => Value;
}
