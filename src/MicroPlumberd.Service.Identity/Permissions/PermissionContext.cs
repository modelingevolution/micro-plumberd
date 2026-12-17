namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Asks <see cref="EffectivePermissionsModel"/> for the user the app's <see cref="IUserAuthContext"/> names. Read at
/// each call, so a view-model built on the next navigation or page load sees a role change (README § "Roles live in
/// the event store"). A scope without a signed-in user holds nothing.
/// </summary>
internal sealed class PermissionContext(EffectivePermissionsModel permissions, IUserAuthContext auth) : IPermissionContext
{
    /// <remarks>
    /// Synchronous because the README's <c>For</c> is: in a Blazor Server circuit the app's user callback awaits an
    /// authentication state that is already set when the circuit starts, so the task has completed.
    /// </remarks>
    public Access For(PermissionId permission) =>
        auth.GetCurrentUserId().GetAwaiter().GetResult() is { Length: > 0 } user
            ? permissions.For(UserIdentifier.Parse(user), permission)
            : default;
}
