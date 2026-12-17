using System.Text.Json.Serialization;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Identifies a permission: the full .NET name of a command type (Write) or a read model type (Read).
/// </summary>
[JsonConverter(typeof(JsonParsableConverter<PermissionId>))]
public readonly record struct PermissionId(string Value) : IParsable<PermissionId>
{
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
    public override string ToString() => Value;
}
