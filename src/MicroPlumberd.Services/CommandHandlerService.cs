using System.Diagnostics;
using System.Text.Json;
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
    IEnumerable<ICommandHandlerStarter> starters) : BackgroundService, IEventHandler, ICommandHandlerReadiness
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
        await base.StopAsync(cancellationToken);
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
            var checkpointStream = $"command-index-checkpoint-{_serviceConventions.AppCommandStreamConvention()}";
            var start = await ReadIndexStartAsync(checkpointStream, stoppingToken);
            var state = new IndexSubscriptionState(plumber.Client, "$idx-ce->SessionIn", start, null, stoppingToken,
                position => SaveIndexPositionAsync(checkpointStream, position, StreamState.Any, stoppingToken));
            var runner = new SubscriptionRunner(plumber, state);
            _subscription = runner;
            await runner.WithHandler(this, MapCommandType);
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

    private async Task<FromAll> ReadIndexStartAsync(string checkpointStream, CancellationToken token)
    {
        var checkpoint = await plumber.Client.ReadOneAsync(Direction.Backwards, checkpointStream, StreamPosition.End, token);
        if (checkpoint is { } saved)
        {
            var position = JsonSerializer.Deserialize<IndexPosition?>(saved.Event.Data.Span);
            return position is null ? FromAll.Start : FromAll.After(new Position(position.Commit, position.Prepare));
        }

        Position? head = null;
        await foreach (var record in plumber.Client.ReadAllAsync(Direction.Backwards, Position.End, maxCount: 1,
                           resolveLinkTos: false, cancellationToken: token))
            head = record.Event.Position;

        await SaveIndexPositionAsync(checkpointStream, head, StreamState.NoStream, token);
        return head is { } last ? FromAll.After(last) : FromAll.Start;
    }

    private Task SaveIndexPositionAsync(string checkpointStream, Position? position, StreamState expected,
        CancellationToken token)
    {
        var checkpoint = position is { } saved ? new IndexPosition(saved.CommitPosition, saved.PreparePosition) : null;
        var data = new EventData(Uuid.NewUuid(), "CommandIndexCheckpoint", JsonSerializer.SerializeToUtf8Bytes(checkpoint));
        return plumber.Client.AppendToStreamAsync(checkpointStream, expected, [data], cancellationToken: token);
    }

    private sealed record IndexPosition(ulong Commit, ulong Prepare);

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
    private bool MapCommandType(string evtType, out Type t) => _eventMapper.TryGetValue(evtType, out t);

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

            catch (Exception ex) // this won't be executed because of business exception, CommandExecutor have try/catch.
                                 // This will be called because there is a problem with parsing arguments.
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
                        var l = plumber.Config.ServiceProvider.GetService<ILogger<CommandHandlerService>>();
                        l?.LogCritical(ex, $"CommandHandler '{executor.GetType()}' encountered unhandled exception. Most likely because of Handle methods throwing unhandled exception or because of arguments parsing/mapping.");

                        throw new FailFastException("Fail-fast encountered. Canceling subscription and throwing unhandled exception.", ex);
                }
            }
    }

    //public async Task Handle(Metadata m, object ev)
    //{
    //    if (_handlersByCommand.TryGetValue(ev.GetType(), out var executor))
    //    {
    //        var tmp = InvocationContext.Current.Clone();
    //        _ = Task.Run(async () =>
    //        {
    //            using var scope = new InvocationScope(tmp);
    //            if(IdDuckTyping.Instance.TryGetGuidId(ev, out var id))
    //                scope.SetCausation(id);
    //            scope.SetUserId(m.UserId());
    //            await executor.Handle(m, ev);
    //        });
    //    } 
    //}


}