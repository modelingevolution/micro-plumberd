using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// An ASP.NET authorization requirement: the caller may use <see cref="Permission"/>, as the request's
/// <see cref="IPermissionContext"/> answers. It is its own handler, so ASP.NET's pass-through handler evaluates it and
/// nothing needs registering. An endpoint's own policy replaces the application's fallback policy on that endpoint; an
/// anonymous caller is refused because <see cref="IPermissionContext"/> grants nobody without a user.
/// </summary>
public sealed class PermissionRequirement(PermissionId permission) : AuthorizationHandler<PermissionRequirement>, IAuthorizationRequirement
{
    /// <summary>The permission the caller must hold.</summary>
    public PermissionId Permission { get; } = permission;

    /// <inheritdoc/>
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.Resource is HttpContext http
            && http.RequestServices.GetRequiredService<IPermissionContext>().For(requirement.Permission).IsGranted)
            context.Succeed(requirement);
        return Task.CompletedTask;
    }

    /// <summary>Names the permission in ASP.NET's "requirements were not met" log line.</summary>
    public override string ToString() => $"Permission {Permission}";
}

/// <summary>The permission check at an endpoint (epic 169 README § "Enforcement": read models over REST and MCP).</summary>
public static class RequirePermissionExtensions
{
    /// <summary>
    /// The endpoint requires the permission of <typeparamref name="T"/> (a read model, or a command), through ASP.NET
    /// authorization: the endpoint's metadata holds an <see cref="AuthorizationPolicy"/> with a <see cref="PermissionRequirement"/>.
    /// </summary>
    public static RouteHandlerBuilder RequirePermission<T>(this RouteHandlerBuilder endpoint) =>
        endpoint.RequireAuthorization(new AuthorizationPolicyBuilder()
            .AddRequirements(new PermissionRequirement(PermissionId.Of<T>()))
            .Build());
}
