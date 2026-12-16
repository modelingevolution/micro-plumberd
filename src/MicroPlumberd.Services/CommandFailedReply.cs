using System.Net;
using KurrentDB.Client;

namespace MicroPlumberd.Services;

/// <summary>The answer a sender reads when its command failed without fault data: <see cref="CommandFailed"/> on its session-out stream.</summary>
internal static class CommandFailedReply
{
    /// <summary>Appends <c>{commandName}Failed</c> for <paramref name="commandId"/> to the sender's <paramref name="sessionOut"/> stream.</summary>
    internal static Task AppendCommandFailed(this PlumberEngine plumber, OperationContext context, string sessionOut, string commandName,
        Guid commandId, TimeSpan duration, string message, HttpStatusCode code) =>
        plumber.AppendEventToStream(context, sessionOut,
            new CommandFailed { CommandId = commandId, Duration = duration, Message = message, Code = code },
            StreamState.Any, $"{commandName}Failed");
}
