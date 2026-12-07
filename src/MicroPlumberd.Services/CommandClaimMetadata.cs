using System.Text.Json;

namespace MicroPlumberd.Services;

/// <summary>
/// What ties a record in the sender's session-out to ONE delivery of a sent command: the stored input event's own id and the
/// destination (the handling application's command stream). Written on <c>{Command}Started</c> and on every new result
/// (feature-003 design.md G1).
/// </summary>
/// <param name="InputEventId">The event id of the command as stored in the sender's session-in stream.</param>
/// <param name="Destination">The handling application, <see cref="IServicesConvention.AppCommandStreamConvention"/>.</param>
internal sealed record CommandClaimMetadata(Guid InputEventId, string Destination)
{
    /// <summary>Reads the claim fields from a record's metadata; false when the record carries none (a 1.4.0 result, or not JSON).</summary>
    public static bool TryRead(ReadOnlyMemory<byte> metadata, out CommandClaimMetadata claim)
    {
        claim = null!;
        if (metadata.IsEmpty) return false;
        try
        {
            using var doc = JsonDocument.Parse(metadata);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty(nameof(InputEventId), out var input) || !input.TryGetGuid(out var inputEventId)
                || !doc.RootElement.TryGetProperty(nameof(Destination), out var destination) || destination.GetString() is not { } name)
                return false;
            claim = new CommandClaimMetadata(inputEventId, name);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
