using System.Net;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Refuses a command a user sent through a door (UI, REST, MCP) when the user's roles do not hold the
/// command's permission, before its handler (epic 169 README § "Enforcement"). The refusal is a fault with
/// code 403 whose message is the permission id.
/// </summary>
/// <remarks>
/// A command sent while a command or an event is being handled is internal: Hop = the handled one's + 1; only Hop 0 is
/// checked, and only when a user is in the operation context.
/// </remarks>
internal sealed class CommandPermissionCheck(EffectivePermissionsModel permissions) : ICommandHandlerCheck
{
    public void Check(object command)
    {
        if (OperationContext.Current is not { } context || context.GetUserId() is not { } userId) return;
        if (context.GetHop() > 0) return;

        var permission = PermissionId.Of(command.GetType());
        if (!permissions.For(UserIdentifier.Parse(userId), permission).IsGranted)
            throw new FaultException(permission.ToString()) { Code = (int)HttpStatusCode.Forbidden };
    }
}
