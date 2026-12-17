namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// "May this user use this permission" (epic 169 README § "The UI: MVVM"). It is itself <see cref="IAccessible"/>,
/// so a single <see cref="Access"/> property can be bound directly.
/// </summary>
public readonly record struct Access(bool IsGranted) : IAccessible
{
    /// <inheritdoc/>
    Access IAccessible.IsAccessible => this;
}
