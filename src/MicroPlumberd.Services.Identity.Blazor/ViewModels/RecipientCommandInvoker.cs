using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Services.Identity.Blazor.ViewModels;

/// <summary>
/// Sends a screen's UI commands to the one recipient the screen shows (a role, a workflow) on the circuit's bus, and
/// gives each command the signed-in user's access to its type. Built by the screen's view-model with what it shows.
/// </summary>
public sealed class RecipientCommandInvoker(ICommandBus bus, IPermissionContext permissions, object recipient) : IUiCommandInvoker
{
    /// <inheritdoc/>
    public IPermissionContext Permissions => permissions;

    /// <inheritdoc/>
    public async Task<bool> SendAsync<TCommand>(TCommand command) where TCommand : notnull
    {
        await bus.SendAsync(recipient, command);
        return true;
    }
}
