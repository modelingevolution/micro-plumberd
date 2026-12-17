using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace MicroPluberd.Examples.Blazor.Identity2.Components.Account;

/// <summary>
/// The signed-in user of one Blazor circuit; empty in every scope that is not a circuit (a request, cron, a hosted
/// service), so a command sent there carries no user. Filled by <see cref="CircuitUserHandler"/>.
/// </summary>
public sealed class CircuitUser
{
    /// <summary>The user's id (the NameIdentifier claim); null when no one is signed in or there is no circuit.</summary>
    public string? UserId { get; private set; }

    internal void Set(ClaimsPrincipal user) => UserId = user.FindFirstValue(ClaimTypes.NameIdentifier);
}

/// <summary>Keeps <see cref="CircuitUser"/> equal to the circuit's authentication state (the ASP.NET Core docs' circuit handler pattern).</summary>
public sealed class CircuitUserHandler(AuthenticationStateProvider authentication, CircuitUser user) : CircuitHandler, IDisposable
{
    public override async Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        authentication.AuthenticationStateChanged += OnChanged;
        user.Set((await authentication.GetAuthenticationStateAsync()).User);
    }

    private void OnChanged(Task<AuthenticationState> state) => _ = Set(state);

    private async Task Set(Task<AuthenticationState> state) => user.Set((await state).User);

    public void Dispose() => authentication.AuthenticationStateChanged -= OnChanged;
}
