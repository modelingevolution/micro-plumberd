namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>A group granted to a role for one kind: Read covers its read models, Write its commands.</summary>
public readonly record struct GroupGrant(PermissionGroupId Group, PermissionKind Kind);
