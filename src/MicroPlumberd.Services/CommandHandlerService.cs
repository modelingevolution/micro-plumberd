using System.Diagnostics;
using System.Net;
using KurrentDB.Client;
using MicroPlumberd.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MicroPlumberd.Services;

/// <summary>
/// Background service that manages command handler subscriptions and executes commands.
/// </summary>
sealed class CommandHandlerService(ILogger<CommandHandlerService> log,
    PlumberEngine plumber,
    IEnumerable<ICommandHandlerStarter> starters) : BackgroundService, IEventHandler, IUnreadableEventHandler, ICommandHandlerReadiness
{
    private readonly Dictionary<Type, IEventHandler> _handlersByCommand = new();
    private readonly IServicesConvention _serviceConventions = plumber.Config.Conventions.ServicesConventions();
    private IAsyncDisposable? _subscription;
    private Dictionary<string, Type> _eventMapper = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>
    /// Gets a value indicating whether the command handler service is ready to process commands.
    /// </summary>
    public bool IsReady => WhenSubscribed.IsCompletedSuccessfully;
    /// <inheritdoc/>
    public Task WhenSubscribed => _ready.Task;
    /// <summary>
    /// Stops the command handler service and disposes subscriptions.
    /// </summary>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>A task representing the asynchronous stop operation.</returns>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _ready.TrySetCanceled();
        if (_subscription != null)
            await _subscription.DisposeAsync();
        _subscription = null;
    }

    /// <summary>
    /// Executes the command handler service, subscribing to the command stream and processing commands.
    /// </summary>
    /// <param name="stoppingToken">A cancellation token to stop the service.</param>
    /// <returns>A task representing the asynchronous execution.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _handlersByCommand.Clear();
            foreach (var i in starters)
            {
                var executor = CommandHandlerExecutor.Create(plumber, i.HandlerType);
                foreach (var c in i.CommandTypes) _handlersByCommand.Add(c, executor);
            }

            if (_handlersByCommand.Count == 0)
            {
                _ready.TrySetResult();
                return;
            }
            _eventMapper = _handlersByCommand.Keys.ToDictionary(x => x.Name);
            _subscription = _serviceConventions.AreCommandHandlersExecutedPersistently()
                ? await plumber.SubscribeEventHandlerPersistently(MapCommandType, _eventMapper.Keys.ToArray(), this,
                    _serviceConventions.AppCommandStreamConvention(), AppDomain.CurrentDomain.FriendlyName, StreamPosition.End, true,
                    token: stoppingToken)
                : await SubscribeToCommandSourceAsync(stoppingToken);
            _ready.TrySetResult();
        }
        catch (OperationCanceledException)
        {
            _ready.TrySetCanceled();
        }
        catch(Exception ex)
        {
            _ready.TrySetException(ex);
            throw;
        }
    }

    /// <summary>Selects the command source once. Only an established index subscription retires the old join.</summary>
    private async Task<IAsyncDisposable> SubscribeToCommandSourceAsync(CancellationToken token)
    {
        try
        {
            await CommandIndexAvailability.RequireSupportedVersionAsync(plumber.HttpBaseUri, token);
            return await SubscribeToCommandIndexAsync(token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
        {
            log.LogWarning(ex, "Command index unavailable ({Reason}); using the legacy command join. The index requires KurrentDB 25.1 or later with indexing enabled.",
                ex.Message);
            return await SubscribeToLegacyCommandJoinAsync(token);
        }
    }

    /// <summary>Uses the 1.4.0 command join and its output tail, including joins disabled by an earlier index startup.</summary>
    private async Task<IAsyncDisposable> SubscribeToLegacyCommandJoinAsync(CancellationToken token)
    {
        var outputStream = _serviceConventions.AppCommandStreamConvention();
        var events = _eventMapper.Keys.ToArray();
        var projections = plumber.ProjectionManagementClient;
        plumber.LogProjectionEnsured(outputStream, await KurrentDBProjectionManagementClientExtensions.TryCreateJoinProjectionBy(
            projections, plumber.Client, outputStream, plumber.ProjectionRegister, events, typeof(CommandHandlerService), token));

        if (await projections.GetStatusAsync(outputStream, cancellationToken: token) is { Status: var status }
            && !IsEnabledProjection(status)
            && (status.StartsWith("Stopped", StringComparison.Ordinal) || status.StartsWith("Faulted", StringComparison.Ordinal)))
            await projections.EnableAsync(outputStream, cancellationToken: token);

        var start = await plumber.Client.TailAsync(outputStream, token);
        return await plumber.SubscribeEventHandler(MapCommandType, events, this, outputStream,
            start, ensureOutputStreamProjection: false, token);
    }

    /// <summary>
    /// feature-003 requirements 5l: commands come from the category index of the session-in streams (every sender, commit order across
    /// command types), starting at "now minus <see cref="IServicesConfig.CommandLookBack"/>". A dropped subscription resumes after the
    /// last command it delivered (<see cref="IndexSubscriptionState"/>, in memory); nothing is stored.
    /// </summary>
    private async Task<IAsyncDisposable> SubscribeToCommandIndexAsync(CancellationToken token)
    {
        var sessionIn = _serviceConventions.SessionInStreamFromSessionIdConvention(Guid.Empty);
        var index = $"$idx-ce-{sessionIn[..sessionIn.IndexOf('-')]}";
        var start = await StartOfLookBackAsync(index, plumber.Config.ServicesConfig().CommandLookBack, token);
        var runner = new SubscriptionRunner(plumber, new IndexSubscriptionState(plumber.Client, index, start, null, token));
        var subscribed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await runner.WithHandler(this, IsHandledCommand, subscribed);
            await subscribed.Task.WaitAsync(token);
            log.LogInformation("Command handler {Destination} subscribes to {Index} from {Start}.",
                _serviceConventions.AppCommandStreamConvention(), index, start);
            await DisableLegacyJoinAsync(token);
            return runner;
        }
        catch
        {
            await runner.DisposeAsync();
            throw;
        }
    }

    /// <summary>Attempts to stop the 1.4.0 command join, whose projection name was its output stream.</summary>
    private async Task DisableLegacyJoinAsync(CancellationToken token)
    {
        var name = _serviceConventions.AppCommandStreamConvention();
        var client = plumber.ProjectionManagementClient;
        try
        {
            await foreach (var projection in client.ListContinuousAsync(cancellationToken: token))
            {
                if (projection.Name != name) continue;

                if (IsEnabledProjection(projection.Status))
                {
                    await client.DisableAsync(name, cancellationToken: token);
                    log.LogInformation("Disabled legacy command join projection {Projection}.", name);
                }

                return;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
        {
            log.LogWarning(ex, "Could not disable legacy command join projection {Projection}. Command index startup will continue.", name);
        }
    }

    // Projection statistics append "(Enabled)" to a stopped or faulted projection that is still enabled.
    private static bool IsEnabledProjection(string status) =>
        status is "Running" or "Starting"
        || status.StartsWith("Running/", StringComparison.Ordinal)
        || status.StartsWith("Starting/", StringComparison.Ordinal)
        || status.EndsWith(" (Enabled)", StringComparison.Ordinal);

    /// <summary>The ONE backwards read, at application start only (5l): after the newest indexed command older than
    /// <paramref name="lookBack"/>; the end when it is zero.</summary>
    private async Task<FromAll> StartOfLookBackAsync(string index, TimeSpan lookBack, CancellationToken token)
    {
        if (lookBack <= TimeSpan.Zero) return await EndOfLogAsync(token);
        var since = DateTime.UtcNow - lookBack;
        await foreach (var indexed in plumber.Client.ReadAllAsync(Direction.Backwards, Position.End, StreamFilter.Prefix(index),
                           maxCount: long.MaxValue, resolveLinkTos: false, cancellationToken: token))
            if (indexed.Event.Created < since)
                return FromAll.After(indexed.Event.Position);
        return FromAll.Start;
    }

    /// <summary>The end as a concrete position, read once at start. The moving <see cref="FromAll.End"/> would be taken again at each
    /// reconnect until the first delivery, so a subscription dropped before it would skip the commands written while it was down.</summary>
    private async Task<FromAll> EndOfLogAsync(CancellationToken token)
    {
        await foreach (var last in plumber.Client.ReadAllAsync(Direction.Backwards, Position.End, maxCount: 1, resolveLinkTos: false,
                           cancellationToken: token))
            return FromAll.After(last.Event.Position);
        return FromAll.Start;
    }

    /// <summary>The index holds every destination's commands: one of another type is not this handler's, and not an error.</summary>
    private bool IsHandledCommand(string evtType, out Type t) => _eventMapper.TryGetValue(evtType, out t);

    /// <summary>
    /// Disposes the service; a readiness not yet completed is canceled.
    /// </summary>
    public override void Dispose()
    {
        _ready.TrySetCanceled();
        base.Dispose();
    }

    /// <summary>
    /// Maps a command event type name to its corresponding CLR type.
    /// </summary>
    /// <param name="evtType">The event type name.</param>
    /// <param name="t">When this method returns, contains the CLR type if mapping succeeded; otherwise, null.</param>
    /// <returns>True if the mapping succeeded; otherwise, false.</returns>
    private bool MapCommandType(string evtType, out Type t)
    {
        if (_eventMapper.TryGetValue(evtType, out t)) return true;
        log.LogError("Found unrecognized command type in app command stream. {CommandType}", evtType);
        return false;
    }
    /// <summary>
    /// Handles incoming command events by dispatching them to registered command handlers.
    /// </summary>
    /// <param name="m">The metadata associated with the event.</param>
    /// <param name="ev">The command event to handle.</param>
    /// <returns>A task representing the asynchronous handle operation.</returns>
    public async Task Handle(Metadata m, object ev)
    {
        if (_serviceConventions.CommandHandlerSkipFilter(m, ev))
            return;

        if (_handlersByCommand.TryGetValue(ev.GetType(), out var executor))
        {
            var tmp =  OperationContext.Current;
            // A command sent to a NAMED queue takes its place in that queue here, in the delivery, so the
            // queue's order is the store's order; it runs when the queue's previous command has ended. A command without
            // a queue is started at once and runs beside everything else, as it always has.
            if (m.QueueName() is { } queue)
                _ = _queues.Enqueue(queue, () => Execute(executor, m, ev, queue));
            else
                _ = Task.Factory.StartNew(() => Execute(executor, m, ev, null));
            Debug.Assert(OperationContext.Current != null);
            Debug.Assert(OperationContext.Current == tmp);
        }
    }

    private readonly NamedCommandQueues _queues = new();

    /// <summary>
    /// A stored command that cannot be read is answered as failed to its sender, the way a handler failure is, and skipped: the
    /// subscription goes on with the next command. It takes no turn in its queue (nothing runs). The sender waits on the command's
    /// Guid id, which the default event-id convention stores as the event's id; metadata with no session is skipped unanswered.
    /// </summary>
    async Task IUnreadableEventHandler.HandleUnreadable(OperationContext context, EventRecord record, EventRecord? link,
        EventDeserializationException failure)
    {
        var commandType = _eventMapper[record.EventType];
        if (ReadableMetadata(context, record, link, commandType) is not { } m || m.SessionId() is not { } session || session == Guid.Empty)
        {
            log.LogError(failure, "Command {CommandType} #{EventNumber} in stream {Stream} cannot be read: skipped, its metadata names no session to answer.",
                failure.EventType, failure.EventNumber, failure.StreamId);
            return;
        }

        var commandId = record.EventId.ToGuid();
        context.SetCausationId(commandId);
        context.SetCorrelationId(m.CorrelationId());
        context.SetUserId(m.UserId());
        await plumber.AppendCommandFailed(context, _serviceConventions.SessionOutStreamFromSessionIdConvention(session),
            _serviceConventions.CommandNameConvention(commandType), commandId, TimeSpan.Zero, failure.Message, HttpStatusCode.InternalServerError);
        log.LogError(failure, "Command {CommandType} #{EventNumber} in stream {Stream} cannot be read: answered as failed and skipped.",
            failure.EventType, failure.EventNumber, failure.StreamId);
    }

    /// <summary>The command's metadata, or null when that cannot be read either.</summary>
    private Metadata? ReadableMetadata(OperationContext context, EventRecord record, EventRecord? link, Type commandType)
    {
        try
        {
            return plumber.ReadMetadata(context, record, link, commandType);
        }
        catch (EventDeserializationException)
        {
            return null;
        }
    }

    /// <summary>Runs one command in its own operation context, under the error policy.</summary>
    private async Task Execute(IEventHandler executor, Metadata m, object ev, string? queue)
    {
        OperationContext.ClearContext();
        Debug.Assert(OperationContext.Current == null);
        var context = OperationContext.Create(Flow.CommandHandler);
        using var scope = context.CreateScope();

        Debug.Assert(OperationContext.Current != null);
        if (IdDuckTyping.Instance.TryGetGuidId(ev, out var id))
            context.SetCausationId(id);

        context.SetCorrelationId(m.CorrelationId());
        context.SetUserId(m.UserId());
        context.SetCommandQueue(queue);
        while (true)
            try
            {
                await executor.Handle(m, ev);
                break;
            }

            catch (Exception ex) // A failure outside the handler (resolving it, writing its answer). The handler's own exception
                                 // is answered by the executor; a command that cannot be read never gets here (HandleUnreadable).
            {
                var decision = await plumber.Config.HandleError(ex, context, default);
                switch (decision)
                {
                    case ErrorHandleDecision.Retry:
                        continue;
                    case ErrorHandleDecision.Cancel:
                        throw new OperationCanceledException("Operation canceled by user.");
                    case ErrorHandleDecision.Ignore:
                        return;
                    case ErrorHandleDecision.FailFast:
                        log.LogCritical(ex, $"CommandHandler '{executor.GetType()}' encountered unhandled exception. Most likely because of Handle methods throwing unhandled exception or because of arguments parsing/mapping.");

                        throw new FailFastException("Fail-fast encountered. Canceling subscription and throwing unhandled exception.", ex);
                }
            }
    }
}
