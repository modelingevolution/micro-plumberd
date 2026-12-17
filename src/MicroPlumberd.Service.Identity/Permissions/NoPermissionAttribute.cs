namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>Marks an event handler (a processor, a saga) that is not a permission; it has no effect on a command.</summary>
/// <remarks>Owner ruling 2026-12-17. Discovery leaves the handler out of the app's tree: no row on the permissions page,
/// nothing the seed grants. A subclass of a marked handler is left out too (the attribute's default inheritance).</remarks>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NoPermissionAttribute : Attribute;
