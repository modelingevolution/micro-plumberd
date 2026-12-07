using System.Text.Json;
using Grpc.Core;
using KurrentDB.Client;
using MicroPlumberd.Utils;
using Microsoft.Extensions.Logging;

namespace MicroPlumberd.Services;

/// <summary>
/// One delivery of an indexed command, to be admitted before its handler is called: the stored input event and the claim this
/// attempt writes. The claim's own event id stays the same across retries of this attempt, so an uncertain append is reconciled
/// by reading it back (feature-003 design.md G1).
/// </summary>
internal sealed record CommandDelivery(Metadata Metadata, object Command, Position InputPosition)
{
    public Uuid ClaimId { get; } = Uuid.NewUuid();
}

/// <summary>
/// Never twice (feature-003 design.md G1-G3): before a handler is called, a <c>{Command}Started</c> record is appended to the
/// SENDER's session-out with the revision just read. The bounded backwards read (from the end down to the input's own position)
/// gives that revision and tells whether this destination already has a result (skip) or a Started without a result
/// (indeterminate: the effect may have happened; not called again) for this input.
/// </summary>
internal sealed class CommandAdmission(KurrentDBClient client, IServicesConvention conventions, ILogger log)
{
    private static readonly TimeSpan UncertainRetryDelay = TimeSpan.FromSeconds(1);
    private readonly string _destination = conventions.AppCommandStreamConvention();

    private enum Found { Nothing, OwnClaim, Started, Result }

    /// <summary>True when this attempt owns the command's admission and the handler may be called.</summary>
    public async Task<bool> AdmitAsync(CommandDelivery delivery, CancellationToken token)
    {
        if (delivery.Metadata.SessionId() is not { } session || session == Guid.Empty)
            return true;   // nobody waits for a sessionless command; the executor handles it as on master

        var sessionOut = conventions.SessionOutStreamFromSessionIdConvention(session);
        while (true)
        {
            var (found, expected) = await ReadAsync(sessionOut, delivery, token);
            switch (found)
            {
                case Found.OwnClaim:
                    return true;
                case Found.Result:
                    log.LogDebug("Command {EventId} already has a result from {Destination}; skipped.", delivery.Metadata.EventId, _destination);
                    return false;
                case Found.Started:
                    log.LogWarning("CommandExecutionIndeterminate: command {InputEventId} of session {SessionId} was started by {Destination} " +
                                   "and has no result; it is not called again.", delivery.Metadata.EventId, session, _destination);
                    return false;
            }

            try
            {
                await client.AppendToStreamAsync(sessionOut, expected, [StartedRecord(delivery)], cancellationToken: token);
                return true;
            }
            catch (WrongExpectedVersionException)
            {
                // another record reached session-out since the read: read again
            }
            catch (Exception ex) when (ex is InvalidOperationException or RpcException { StatusCode: StatusCode.Unavailable or StatusCode.DeadlineExceeded })
            {
                // the append may or may not have landed: the next read finds this attempt's own claim if it did
                log.LogWarning(ex, "Started append for command {InputEventId} is uncertain; reading session-out again.", delivery.Metadata.EventId);
                await Task.Delay(UncertainRetryDelay, token);
            }
        }
    }

    private async Task<(Found, StreamState)> ReadAsync(string sessionOut, CommandDelivery delivery, CancellationToken token)
    {
        var read = client.ReadStreamAsync(Direction.Backwards, sessionOut, StreamPosition.End, resolveLinkTos: false, cancellationToken: token);
        if (await read.ReadState == ReadState.StreamNotFound)
            return (Found.Nothing, StreamState.NoStream);

        StreamState? expected = null;
        await foreach (var record in read)
        {
            expected ??= StreamState.StreamRevision(record.Event.EventNumber.ToUInt64());
            if (record.Event.Position < delivery.InputPosition) break;
            if (!CommandClaimMetadata.TryRead(record.Event.Metadata, out var claim)
                || claim.InputEventId != delivery.Metadata.EventId || claim.Destination != _destination)
                continue;
            if (!IsStarted(record.Event.EventType)) return (Found.Result, expected.Value);
            return (record.Event.EventId == delivery.ClaimId ? Found.OwnClaim : Found.Started, expected.Value);
        }
        return (Found.Nothing, expected ?? StreamState.NoStream);
    }

    private EventData StartedRecord(CommandDelivery delivery)
    {
        var commandName = conventions.CommandNameConvention(delivery.Command.GetType());
        var commandId = IdDuckTyping.Instance.TryGetGuidId(delivery.Command, out var id) ? id : Guid.Empty;
        return new EventData(delivery.ClaimId, StartedEventName(commandName),
            JsonSerializer.SerializeToUtf8Bytes(new { CommandId = commandId }),
            JsonSerializer.SerializeToUtf8Bytes(new CommandClaimMetadata(delivery.Metadata.EventId, _destination)));
    }

    /// <summary>The claim's event type: <c>{Command}Started</c>.</summary>
    public static string StartedEventName(string commandName) => $"{commandName}Started";

    /// <summary>A claim record, not a result: the sender's reply waiter ignores it.</summary>
    public static bool IsStarted(string eventType) => eventType.EndsWith("Started", StringComparison.Ordinal);
}
