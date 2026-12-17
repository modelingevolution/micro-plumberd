using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>The read permission an endpoint asks before it answers; it is in the endpoint's metadata.</summary>
public sealed record RequiresRead(PermissionId Permission);

/// <summary>The read check at a query endpoint (epic 169 README § "Enforcement": read models over REST and MCP).</summary>
public static class RequireReadExtensions
{
    /// <summary>
    /// Before the handler, asks the request's <see cref="IPermissionContext"/> whether the caller may read
    /// <typeparamref name="TReadModel"/>: if not, answers 403 whose title is the permission id. Adds <see cref="RequiresRead"/>
    /// to the endpoint's metadata.
    /// </summary>
    public static RouteHandlerBuilder RequireRead<TReadModel>(this RouteHandlerBuilder endpoint)
    {
        var permission = PermissionId.Of<TReadModel>();
        return endpoint
            .WithMetadata(new RequiresRead(permission))
            .AddEndpointFilter(async (context, next) =>
                context.HttpContext.RequestServices.GetRequiredService<IPermissionContext>().For(permission).IsGranted
                    ? await next(context)
                    : Results.Problem(title: permission.ToString(), statusCode: StatusCodes.Status403Forbidden));
    }
}
