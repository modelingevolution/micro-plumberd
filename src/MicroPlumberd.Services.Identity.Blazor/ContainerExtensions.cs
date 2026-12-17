using MicroPlumberd.Services.Identity.Blazor.Components.RolePermissions;
using MicroPlumberd.Services.Identity.Blazor.Components.Roles;
using MicroPlumberd.Services.Identity.Roles;
using MicroPlumberd.Services;
using Microsoft.Extensions.DependencyInjection;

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
    /// Adds the roles list (<see cref="RolesList"/>, its view-model per circuit) and the handler of its commands
    /// (<see cref="RolesCommandHandler"/>: add, rename, delete through RoleManager). Needs <c>AddPlumberdIdentity</c>.
    /// </summary>
    public static IServiceCollection AddRolesList(this IServiceCollection services) =>
        services.AddScoped<RolesListVm>().AddScoped<AddRoleVm>().AddScoped<RenameRoleVm>().AddScoped<DeleteRoleVm>()
            .AddScopedCommandHandler<RolesCommandHandler>();
}
