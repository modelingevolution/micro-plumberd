namespace MicroPlumberd;

/// <summary>Marks an event handler (a processor, a saga) that is not a permission; it has no effect on a command.</summary>
/// <remarks>Identity's permission discovery leaves the handler out of the app's tree: no row on the permissions page,
/// nothing the seed grants.</remarks>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NoPermissionAttribute : Attribute;
