using Microsoft.Extensions.Logging;

namespace MicroPlumberd.Services;

/// <summary>
/// Counts the start-up backlog commands skipped because they were as old as the time to live, and reports them in ONE log line
/// when the index subscription first catches up (feature-003 design.md L1). Commands before the window's start are never read.
/// </summary>
internal sealed class StartupExpiry(ILogger log, string destination, TimeSpan timeToLive)
{
    private int _count;
    private TimeSpan _oldest;
    private int _reported;

    public void Skipped(TimeSpan age)
    {
        Interlocked.Increment(ref _count);
        if (age > _oldest) _oldest = age;
    }

    public void Report()
    {
        if (Interlocked.Exchange(ref _reported, 1) == 1) return;
        log.LogInformation("CommandStartupExpirySummary: {Destination} skipped {ExpiredCount} commands older than {TimeToLive} at start " +
                           "(oldest {OldestAge}); commands before the start-up window were not read.", destination, _count, timeToLive, _oldest);
    }
}
