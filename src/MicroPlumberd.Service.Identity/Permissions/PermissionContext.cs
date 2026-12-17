namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Asks <see cref="EffectivePermissionsModel"/> for one user, read at each call. In a handler's scope
/// (<see cref="HandlerScope"/>) that is the sender of what is handled: the operation context's user, which a nested
/// command carries down from the original sender; in a scoped event handler, the user whose command caused the event.
/// Anywhere else (a circuit, a request) it is the user the app's <see cref="IUserAuthContext"/> names, also inside the
/// async flow of a handler. With no user it refuses. The handler's answer needs the scoped bus
/// (<c>scopedCommandBus: true</c>); with a singleton bus every context asks the app's callback, as before.
/// </summary>
internal sealed class PermissionContext(EffectivePermissionsModel permissions, IUserAuthContext auth, HandlerScope scope) : IPermissionContext
{
    public Access For(PermissionId permission) =>
        User() is { } user ? permissions.For(UserIdentifier.Parse(user), permission) : default;

    /// <remarks>
    /// The callback is asked synchronously because the README's <c>For</c> is: in a Blazor Server circuit the app's user
    /// callback awaits an authentication state that is already set when the circuit starts, so the task has completed.
    /// </remarks>
    private string? User() =>
        scope.IsHandler && OperationContext.Current is { } handled
            ? handled.GetUserId()
            : auth.GetCurrentUserId().GetAwaiter().GetResult();
}
