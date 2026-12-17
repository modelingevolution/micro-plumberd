using MicroPlumberd.Services.Identity.Roles;
using Microsoft.Extensions.Localization;

namespace MicroPlumberd.Services.Identity.Blazor.Components.Roles;

/// <summary>The words of a <see cref="RoleRefused"/>, from <c>RoleRefusals.resx</c> in the user's culture: one line per code, the role's name
/// as <c>{0}</c>; a code without a text shows as the code.</summary>
public sealed class RoleRefusals
{
    /// <summary>The refusal's words.</summary>
    public static string Of(IStringLocalizer<RoleRefusals> texts, RoleRefused refused) =>
        string.Join(", ", refused.Codes.Select(code => texts[code] is { ResourceNotFound: false } text ? string.Format(text, refused.Role) : code));
}
