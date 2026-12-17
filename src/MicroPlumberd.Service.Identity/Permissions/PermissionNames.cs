using Microsoft.Extensions.Localization;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Display names of permissions and groups from the app's <c>Permissions.resx</c>, in the current UI culture
/// (epic 169 README § "Display names are resources"). A missing name shows its key.
/// </summary>
public sealed class PermissionNames(IStringLocalizerFactory localizers, PermissionTreeSource app)
{
    private readonly IStringLocalizer _names = localizers.Create("Permissions", app.Name);

    /// <summary>The name of a permission: key <c>Permission.{id}.Name</c>.</summary>
    public string Of(PermissionId permission) => _names[$"Permission.{permission}.Name"];

    /// <summary>The name of a group: key <c>PermissionGroup.{group id}.Name</c>.</summary>
    public string Of(PermissionGroupId group) => _names[$"PermissionGroup.{group}.Name"];
}
