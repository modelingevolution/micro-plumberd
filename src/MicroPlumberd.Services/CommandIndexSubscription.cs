using KurrentDB.Client;
using Microsoft.Extensions.Logging;

namespace MicroPlumberd.Services;

/// <summary>
/// The command handler's catch-up subscription to the category index of the session-in streams (<c>$idx-ce-&gt;SessionIn</c> by
/// default): every command of every sender in commit order, from the start-up window (feature-003 design.md I1-I3). After a drop
/// it resubscribes after the last delivered command; nothing is stored.
/// </summary>
internal sealed class CommandIndexSubscription(KurrentDBClient client, string index, ILogger log) : IAsyncDisposable
{
    private static readonly TimeSpan ResubscribeDelay = TimeSpan.FromSeconds(5);
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;

    /// <summary>The index stream of the session-in category, e.g. <c>$idx-ce-&gt;SessionIn</c> for <c>&gt;SessionIn-{id}</c>.</summary>
    public static string IndexOf(IServicesConvention conventions)
    {
        var sessionIn = conventions.SessionInStreamFromSessionIdConvention(Guid.Empty);
        return $"$idx-ce-{sessionIn[..sessionIn.IndexOf('-')]}";
    }

    /// <summary>Starts delivering from <paramref name="start"/>; <paramref name="onCommand"/> is awaited per indexed record,
    /// <paramref name="onCaughtUp"/> when the subscription reaches the live end.</summary>
    public void Start(FromAll start, Func<ResolvedEvent, Task> onCommand, Action onCaughtUp, CancellationToken token)
    {
        var stop = CancellationTokenSource.CreateLinkedTokenSource(token, _stop.Token).Token;
        _loop = Task.Run(() => RunAsync(start, onCommand, onCaughtUp, stop), stop);
    }

    private async Task RunAsync(FromAll position, Func<ResolvedEvent, Task> onCommand, Action onCaughtUp, CancellationToken token)
    {
        var filter = new SubscriptionFilterOptions(StreamFilter.Prefix(index));
        while (!token.IsCancellationRequested)
        {
            try
            {
                await using var subscription = client.SubscribeToAll(position, resolveLinkTos: false, filterOptions: filter, cancellationToken: token);
                await foreach (var message in subscription.Messages.WithCancellation(token))
                    switch (message)
                    {
                        case StreamMessage.Event(var e):
                            await onCommand(e);
                            position = FromAll.After(e.Event.Position);
                            break;
                        case StreamMessage.CaughtUp:
                            onCaughtUp();
                            break;
                    }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Command index subscription '{Index}' dropped; resubscribing in {Delay}.", index, ResubscribeDelay);
                try { await Task.Delay(ResubscribeDelay, token); }
                catch (OperationCanceledException) { return; }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }
}
