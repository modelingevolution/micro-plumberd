using MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Services.Identity.Blazor;

/// <summary>Registers the view-models of the identity screens.</summary>
public static class ContainerExtensions
{
    /// <summary>
    /// Adds the role-permissions page (<c>/roles/{Id}/permissions</c>, epic 169). Needs
    /// <c>AddPermissionTree</c> and <c>AddPlumberdIdentity</c> from MicroPlumberd.Services.Identity.
    /// </summary>
    public static IServiceCollection AddRolePermissionsPage(this IServiceCollection services) =>
        services.AddScoped<RolePermissionsVm>();
}
