using MicroPlumberd.Services.Identity.Blazor.Components.Navigation;
using MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;
using MicroPlumberd.Services.Identity.Permissions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MicroPlumberd.Services.Identity.Blazor;

/// <summary>Registers the view-models of the identity screens.</summary>
public static class ContainerExtensions
{
    /// <summary>
    /// Adds the role-permissions page (<c>/roles/{Id}/permissions</c>). Needs
    /// <c>AddPermissionTree</c> and <c>AddPlumberdIdentity</c> from MicroPlumberd.Services.Identity.
    /// </summary>
    public static IServiceCollection AddRolePermissionsPage(this IServiceCollection services) =>
        services.AddScoped<RolePermissionsVm>();

    /// <summary>
    /// Registers a nav entry: the addresses under <paramref name="path"/> open, and its menu entry shows, for a user who
    /// holds at least one permission under <paramref name="group"/> (<see cref="INavAccess"/>, <c>AccessRouteView</c>).
    /// Needs <c>AddPermissionTree</c> and <c>AddPlumberdIdentity</c> from MicroPlumberd.Services.Identity.
    /// </summary>
    public static IServiceCollection AddNavEntry(this IServiceCollection services, string path, PermissionGroupId group)
    {
        services.AddSingleton(new NavEntry(path, group));
        services.TryAddScoped<INavAccess, NavAccess>();
        return services;
    }
}
