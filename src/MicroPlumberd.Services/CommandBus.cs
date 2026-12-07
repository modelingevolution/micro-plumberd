using System.Runtime.CompilerServices;



using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography.X509Certificates;
using KurrentDB.Client;
using MicroPlumberd;
using MicroPlumberd.Api;
using MicroPlumberd.Collections;
using MicroPlumberd.Services;

using MicroPlumberd.Utils;
using Microsoft.Extensions.Logging;

namespace MicroPlumberd.Services;

/// <summary>
/// Provides command bus functionality for sending commands and receiving execution results via EventStore streams.
/// </summary>
internal class CommandBus : ICommandBus, IEventHandler
{
    private readonly IPlumberApi _plumber;
    private readonly PlumberEngine _engine;
    private readonly ICommandBusPool _pool;
    private readonly ILogger<CommandBus> _log;
    private readonly string _streamIn;
    private readonly string _streamOut;
    private readonly ConcurrentDictionary<Guid, CommandExecutionResults> _handlers = new();
    private readonly ConcurrentDictionary<string, Type> _commandMapping = new();
    private readonly ConcurrentHashSet<Type> _supportedCommands = new();
    private AsyncLazy<bool> _initialized;
    private readonly object _sync = new object();
    private IAsyncDisposable? _subscription;
    /// <summary>
    /// Gets the unique session ID for this command bus instance.
    /// </summary>
    public Guid SessionId { get; } = Guid.NewGuid();
    /// <summary>
    /// Initializes a new instance of the <see cref="CommandBus"/> class.
    /// </summary>
    /// <param name="plumber">The plumber API instance.</param>
    /// <param name="pool">The command bus pool that owns this instance.</param>
    /// <param name="log">The logger instance.</param>
    /// <param name="engine">The engine the plumber runs on; appends each send under a fresh event id.</param>
    public CommandBus(IPlumberApi plumber, PlumberEngine engine, ICommandBusPool pool, ILogger<CommandBus> log)
    {
        _plumber = plumber;
        _engine = engine;
        _pool = pool;
        _log = log;
        var servicesConventions = plumber.Config.Conventions.ServicesConventions();
        _streamIn = servicesConventions.SessionInStreamFromSessionIdConvention(SessionId);
        _streamOut = servicesConventions.SessionOutStreamFromSessionIdConvention(SessionId);
        // Not cached on failure: a set-up that failed (e.g. a store refusing appends while it starts) runs again on the next send
        // (feature-017 design.md § slice B1).
        _initialized = new AsyncLazy<bool>(OnInitialize, cacheFailure: false);
    }

    /// <summary>
    /// Initializes the command bus by setting up stream metadata and subscriptions.
    /// </summary>
    /// <returns>A task representing the asynchronous initialization, with a result of true when complete.</returns>
    private async Task<bool> OnInitialize()
    {
        // StreamState.Any: an earlier set-up attempt of this session that already wrote the same metadata is accepted.
        await _plumber.Client.SetStreamMetadataAsync(_streamIn, StreamState.Any, new KurrentDB.Client.StreamMetadata(maxAge: TimeSpan.FromDays(30)));
        await _plumber.Client.SetStreamMetadataAsync(_streamOut, StreamState.Any, new KurrentDB.Client.StreamMetadata(maxAge: TimeSpan.FromDays(30)));
        // FromStream.Start: the out stream is new by construction (new SessionId per bus), so every answer on it is ours,
        // including one that lands before the server confirms this subscription.
        _subscription = await _plumber.SubscribeEventHandler(TryMapEventResponse, null, this, _streamOut, FromStream.Start, false);
        _log.LogDebug("Session {steamId} subscribed.", _streamOut);
       
        return true;
    }

    /// <summary>
    /// Attempts to map an event response type name to its corresponding CLR type.
    /// </summary>
    /// <param name="type">The event type name.</param>
    /// <param name="t">When this method returns, contains the CLR type if mapping succeeded; otherwise, null.</param>
    /// <returns>True if the mapping succeeded; otherwise, false.</returns>
    private bool TryMapEventResponse(string type, out Type t)
    {
        if (_commandMapping.TryGetValue(type, out t)) return true;
        if (CommandAdmission.IsStarted(type)) return false;   // a handler's claim, not a reply

        string supportedMessages = string.Join("\r\n-> ", _commandMapping.Keys);
        string helpMsg;
        int index = type.IndexOf("Failed<");
        if (index != -1)
        {
            string arg = type.Substring(index + 7);
            helpMsg = $"\r\nHave you forgotten to decorate command with [ThrowsFaultException<{arg}] attribute??";
        }
        else
            helpMsg = string.Empty;
        _log.LogWarning("Received unrecognized message type: {type}; Supported message types:{supportedMessages}"+ helpMsg, type, supportedMessages);
        return false;

    }

    private readonly IdDuckTyping _idTyping = new();

    /// <inheritdoc/>
    public async Task QueueAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = true, CancellationToken token = default)
    {
        using var scope = await _pool.RentScope(token);
        await scope.SendAsync(recipientId, command, timeout ?? TimeSpan.FromDays(7), fireAndForget, token);
    }
    /// <inheritdoc/>
    public async Task QueueAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = true, CancellationToken token = default)
    {
        queue.NameOrThrow();   // default(CommandQueue) is not a queue
        using var scope = await _pool.RentScope(token);
        await scope.SendAsync(recipientId, command, queue, timeout ?? TimeSpan.FromDays(7), fireAndForget, token);
    }
    /// <inheritdoc/>
    public Task SendAsync(object recipientId, object command, TimeSpan? timeout = null, bool fireAndForget = false, CancellationToken token = default)
        => SendCore(recipientId, command, null, timeout, fireAndForget, token);

    /// <inheritdoc/>
    public Task SendAsync(object recipientId, object command, CommandQueue queue, TimeSpan? timeout = null, bool fireAndForget = false, CancellationToken token = default)
    {
        // default(CommandQueue) is not a queue and is refused.
        return SendCore(recipientId, command, queue.NameOrThrow(), timeout, fireAndForget, token);
    }

    /// <param name="queue">The named queue, or null: no queue, the command runs beside everything else.</param>
    private async Task SendCore(object recipientId, object command, string? queue, TimeSpan? timeout, bool fireAndForget, CancellationToken token)
    {
        var commandId = GetCommandId(command);
        using var context = OperationContext.GetOrCreate(Flow.Component);

        // A handler running in a queue that sends to the SAME queue and waits would wait for itself.
        if (queue is not null && !fireAndForget && string.Equals(context.Context.GetCommandQueue(), queue, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"A command running in the queue '{queue}' sent {command.GetType().Name} to the same queue and waits for it: it would wait for itself. Send it fire-and-forget, or to another queue.");

        var causationId = context.Context.GetCausationId() ?? commandId;
        var userId = context.Context.GetUserId();
        var correlationId = context.Context.GetCorrelationId() ?? commandId;
        var retById = IdDuckTyping.Instance.TryGetGuidId(command, out var id) ? id : correlationId;

        // A send to a NAMED queue carries the queue's name; the handler service orders by it.
        // Without a queue the metadata is exactly what it has always been.
        object metadata = queue is null
            ? new
            {
                CorrelationId = (Guid)correlationId!,
                CausationId = (Guid)causationId!,
                RecipientId = recipientId.ToString(),
                SessionId = SessionId,
                UserId = userId
            }
            : new
            {
                CorrelationId = (Guid)correlationId!,
                CausationId = (Guid)causationId!,
                RecipientId = recipientId.ToString(),
                SessionId = SessionId,
                UserId = userId,
                Queue = queue
            };

        var executionResults = new CommandExecutionResults();
        if (!_handlers.TryAdd(retById, executionResults))
            throw new InvalidOperationException("This command is being executed.");

        //Debug.WriteLine($"===> {SessionId} expects results from command id: {retById}, Context causation is: {InvocationContext.Current.CausactionId()}");
        
        CheckMapping(command);
        await _initialized.Value;

        // Every send is a new stored event, also when the payload repeats a command id (design.md G2).
        await _engine.AppendEvent(context.Context, _streamIn, StreamState.Any, Uuid.NewUuid(), command, metadata, token);

        if (fireAndForget)
            return;
        
        bool receivedReturn;
        try
        {
            receivedReturn = await executionResults.IsReady.Task.WaitAsync(timeout ?? _plumber.Config.ServicesConfig().DefaultTimeout, token);
        }
        finally
        {
            // The wait is over: the same command id may be sent again at once (each send is a new command, design.md G2).
            _handlers.TryRemove(KeyValuePair.Create(retById, executionResults));
        }
        if (!executionResults.IsSuccess)
        {
            if (!receivedReturn)
                throw new TimeoutException("Command execution timeout.");
            else if (executionResults.ErrorData != null)
                throw FaultException.Create(executionResults.ErrorMessage, executionResults.ErrorData, (int)executionResults.ErrorCode);
            throw new FaultException(executionResults.ErrorMessage);
        }
    }

    /// <summary>
    /// Extracts or generates a command ID from the command object.
    /// </summary>
    /// <param name="command">The command object.</param>
    /// <returns>The command ID.</returns>
    private Guid GetCommandId(object command)
    {
        Guid commandId = Guid.NewGuid();
        if (command is IId iid)
        {
            commandId = iid.Uuid;
        }
        else
        {
            var tmpId = _idTyping.GetId(command);
            if (tmpId is Guid g)
            {
                commandId = g;
            }
            else commandId = Guid.NewGuid();
        }

        return commandId;
    }

    /// <summary>
    /// Checks and registers command type mappings for result events.
    /// </summary>
    /// <param name="command">The command object.</param>
    private void CheckMapping(object command)
    {
        var cmdType = command.GetType();
        if (_supportedCommands.Contains(cmdType)) return;
        if (!_supportedCommands.Add(cmdType)) return;

        foreach (var (name, type) in _plumber.Config.Conventions.ServicesConventions().CommandMessageTypes(cmdType))
            _commandMapping.TryAdd(name, type);
    }

    /// <inheritdoc/>
    async Task IEventHandler.Handle(Metadata m, object ev)
    {
        var causationId = ev is ICommandSource cs ? cs.CommandId : (m.CausationId() ?? Guid.Empty);
        if (_handlers.TryGetValue(causationId, out var results))
        {
            if (await results.Handle(m, ev))
            {
                _handlers.TryRemove(KeyValuePair.Create(causationId, results));   // only this send's waiter, not a later resend's
                _log.LogDebug("Command execution confirmed: {CommandType}", ev.GetType().GetFriendlyName());
            }
        } 
        else 
            _log.LogDebug("Session event unhandled. CausationId: {CausationId}, SessionId: {SessionId}, Stream: {StreamId}", causationId, SessionId, _streamOut);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _subscription?.DisposeAsync() ?? ValueTask.CompletedTask;
    /// <inheritdoc/>
    public void Dispose() => _ = DisposeAsync();
}

