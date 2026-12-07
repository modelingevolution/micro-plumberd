using KurrentDB.Client;

namespace MicroPlumberd.Services;

/// <summary>
/// The handler's start-up window over the category index of the session-in streams (feature-003 design.md I3, L1, L2): the
/// subscription starts after the newest indexed command older than the time to live, and a command of the start-up backlog
/// (committed at or before <see cref="Boundary"/>) is skipped when it was that old at start. No position is stored: every start
/// computes the window again.
/// </summary>
/// <param name="Start">Where the index subscription starts.</param>
/// <param name="Boundary">The newest record of the log when the handler started; later records are live and never expire.</param>
/// <param name="StartedAt">The handler host's UTC clock right after <see cref="Boundary"/> was read.</param>
/// <param name="TimeToLive">The configured time to live (<see cref="IServicesConfig.CommandTimeToLive"/>).</param>
internal sealed record CommandStartWindow(FromAll Start, Position Boundary, DateTime StartedAt, TimeSpan TimeToLive)
{
    /// <summary>Reads the log's head, then the index backwards until the first command older than <paramref name="timeToLive"/>.</summary>
    public static async Task<CommandStartWindow> SeekAsync(KurrentDBClient client, string index, TimeSpan timeToLive, CancellationToken token)
    {
        var boundary = Position.Start;
        await foreach (var head in client.ReadAllAsync(Direction.Backwards, Position.End, maxCount: 1, resolveLinkTos: false,
                           cancellationToken: token))
            boundary = head.Event.Position;
        var startedAt = DateTime.UtcNow;

        var start = FromAll.Start;
        await foreach (var indexed in client.ReadAllAsync(Direction.Backwards, Position.End, StreamFilter.Prefix(index),
                           maxCount: long.MaxValue, resolveLinkTos: false, cancellationToken: token))
        {
            if (startedAt - indexed.Event.Created < timeToLive) continue;
            start = FromAll.After(indexed.Event.Position);
            break;
        }
        return new CommandStartWindow(start, boundary, startedAt, timeToLive);
    }

    /// <summary>The age at start of a start-up backlog command; null for a live one (committed after <see cref="Boundary"/>).</summary>
    public TimeSpan? BacklogAge(EventRecord command) =>
        command.Position <= Boundary ? StartedAt - command.Created : null;

    /// <summary>A start-up backlog command as old as the time to live, or older: it is skipped.</summary>
    public bool IsExpired(EventRecord command) => BacklogAge(command) >= TimeToLive;
}
