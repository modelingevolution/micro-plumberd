using System.Net;

namespace MicroPlumberd.Services.Identity.Permissions;

/// <summary>
/// Refuses a command whose sender's roles do not hold the command's permission, before its handler
/// (epic 169 README § "Enforcement": commands, from any door). A command sent with no user in the
/// operation context is not checked. The refusal is a fault with code 403 whose message is the permission id.
/// </summary>
internal sealed class CommandPermissionCheck(EffectivePermissionsModel permissions) : ICommandHandlerCheck
{
    public void Check(object command)
    {
        if (OperationContext.Current?.GetUserId() is not { } userId) return;

        var permission = PermissionId.Of(command.GetType());
        if (!permissions.For(UserIdentifier.Parse(userId), permission).IsGranted)
            throw new FaultException(permission.ToString()) { Code = (int)HttpStatusCode.Forbidden };
    }
}
