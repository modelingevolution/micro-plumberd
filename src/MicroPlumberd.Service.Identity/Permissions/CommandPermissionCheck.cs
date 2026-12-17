using System.Net;
using MicroPlumberd.Utils;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Refuses a command a user sent through a door (UI, REST, MCP) when the user's roles do not hold the
/// command's permission, before its handler (epic 169 README § "Enforcement"). The refusal is a fault with
/// code 403 whose message is the permission id.
/// </summary>
/// <remarks>
/// Checked: a user id is in the operation context AND the command starts its own correlation (the store
/// path restores the command's <c>$correlationId</c> into the context, the direct path sets the same; a
/// door's send leaves it equal to the command's id). A command sent by a handler, a processor or cron
/// carries the correlation of what caused it: that is the system acting, not checked (ruling of the lead
/// of leads, 2026-12-17T11:18:30Z).
/// </remarks>
internal sealed class CommandPermissionCheck(EffectivePermissionsModel permissions) : ICommandHandlerCheck
{
    public void Check(object command)
    {
        if (OperationContext.Current is not { } context || context.GetUserId() is not { } userId) return;
        if (!SentThroughADoor(context, command)) return;

        var permission = PermissionId.Of(command.GetType());
        if (!permissions.For(UserIdentifier.Parse(userId), permission).IsGranted)
            throw new FaultException(permission.ToString()) { Code = (int)HttpStatusCode.Forbidden };
    }

    /// <summary>No correlation (nothing caused it), or the correlation the command itself started. A command whose id is not a
    /// Guid starts none: with a correlation in the context, something else caused it.</summary>
    private static bool SentThroughADoor(OperationContext context, object command) =>
        context.GetCorrelationId() is not { } correlation || IdDuckTyping.Instance.GetId(command) is Guid id && correlation == id;
}
