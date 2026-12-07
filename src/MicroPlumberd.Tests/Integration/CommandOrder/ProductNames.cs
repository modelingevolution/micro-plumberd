using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.Integration.CommandOrder;

/// <summary>
/// The product names these tests need and the requirement does not fix (feature 003, requirements §§5c-5j). Each member is written
/// against the name the implementation gives it (codex-mp, tools/NAMES-for-tests.md); until that name exists it throws, so the test
/// that needs it is red with this sentence, never silently green. Nothing else in these tests names product API beyond master's.
/// </summary>
internal static class ProductNames
{
    /// <summary>Requirement 5i: ONE configured time to live, default 30 seconds. Sets it on the handler host's configuration.</summary>
    public static void SetTimeToLive(IPlumberConfig config, TimeSpan timeToLive) =>
        throw new NotImplementedException("needs the product's name: the configuration of the time to live (requirement 5i)");

    /// <summary>Requirement 5j: the record written to the sender's session-out before the handler is called. The requirement names it
    /// "Started"; the design's form is "{CommandName}Started".</summary>
    public static bool IsStartedRecord(string eventType) => eventType.EndsWith("Started", StringComparison.Ordinal);

    /// <summary>The result records master writes to session-out (CommandHandlerScopedExecutor: "{CommandName}Executed",
    /// "{CommandName}Failed", "{CommandName}Failed&lt;Fault&gt;").</summary>
    public static bool IsTerminalRecord(string eventType) =>
        eventType.EndsWith("Executed", StringComparison.Ordinal) || eventType.Contains("Failed", StringComparison.Ordinal);
}
