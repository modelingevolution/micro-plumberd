using KurrentDB.Client;
using Microsoft.Extensions.DependencyInjection;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace MicroPlumberd;

/// <summary>
/// Stream-backed (projection output-stream) subscription state — the existing behaviour, refactored behind
/// <see cref="ISubscriptionState"/> so the shared loop can also drive the index-backed
/// <see cref="IndexSubscriptionState"/>. Subscribes via <c>SubscribeToStream</c> and resumes on the stream-local
/// revision (<c>FromStream.After(OriginalEventNumber)</c>).
/// </summary>
record SubscriptionRunnerState : ISubscriptionState
{
    private IDisposable? _subscription;

    public SubscriptionRunnerState(FromStream initialPosition, KurrentDBClient client, string streamName, UserCredentials? userCredentials, CancellationToken cancellationToken)
    {
        _initialPosition = initialPosition;
        _client = client;
        this.StreamName = streamName;
        this.UserCredentials = userCredentials;
        this.CancellationToken = cancellationToken;
        Position = initialPosition;
    }

    public ISubscriptionSession Subscribe()
    {
        // Loud guard against the SPIKE-2a/SPIKE-9 footgun: an index read stream is NOT directly subscribable —
        // SubscribeToStream("$idx-user-…") silently delivers ZERO events. Fail LOUD instead of hanging silent.
        // Index streams are ONLY ever read via filtered $all (IndexSubscriptionState).
        if (StreamName.StartsWith(UserDefinedIndex.IndexStreamPrefixRoot, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"'{StreamName}' is a user-defined-index read stream and cannot be consumed via SubscribeToStream "
                + "(it silently delivers zero events — SPIKE-2a/SPIKE-9). Use IndexSubscriptionState (filtered "
                + "SubscribeToAll + StreamFilter.Prefix) instead. See docs/design-index-backed-merge-streams.md.");

        var result = _client.SubscribeToStream(StreamName, Position, true, UserCredentials, CancellationToken);
        _subscription = result;
        return new KurrentSubscriptionSession(result);
    }

    public void Advance(ResolvedEvent e) => Position = FromStream.After(e.OriginalEventNumber);

    public FromStream Position { get; set; }
    private readonly FromStream _initialPosition;
    private readonly KurrentDBClient _client;
    public string StreamName { get; init; }
    public UserCredentials? UserCredentials { get; init; }
    public CancellationToken CancellationToken { get; init; }

    public void Dispose()
    {
        _subscription?.Dispose();
    }


};
/// <summary>
/// The one-record stream read shared by <see cref="SubscriptionSeeker"/> and the command handler's start position
/// (feature-017 design.md § slice B1).
/// </summary>
internal static class StreamReadOneExtensions
{
    /// <summary>Reads one record of <paramref name="stream"/> from <paramref name="position"/>; <c>null</c> when the stream does not exist.</summary>
    internal static async Task<ResolvedEvent?> ReadOneAsync(this KurrentDBClient client, Direction direction, string stream,
        StreamPosition position, CancellationToken token)
    {
        var records = client.ReadStreamAsync(direction, stream, position, 1, cancellationToken: token);
        if (await records.ReadState == ReadState.StreamNotFound)
            return null;
        return await records.FirstAsync(token);
    }

    /// <summary>
    /// The position after the last record of <paramref name="stream"/> at the time of the read: a subscription made from it
    /// receives every record appended after this call. No stream yet ⇒ <see cref="FromStream.Start"/> (all of it is new).
    /// </summary>
    internal static async Task<FromStream> TailAsync(this KurrentDBClient client, string stream, CancellationToken token)
    {
        var last = await client.ReadOneAsync(Direction.Backwards, stream, StreamPosition.End, token);
        return last is null ? FromStream.Start : FromStream.After(last.Value.OriginalEventNumber);
    }
}

class SubscriptionSeeker(PlumberEngine plumber, string streamName, FromRelativeStreamPosition start,
    UserCredentials? userCredentials = null, CancellationToken cancellationToken = default) : ISubscriptionRunner
{
    private SubscriptionRunner? _runner;

    
    private async Task<SubscriptionRunnerState> Subscribe()
    {
        StreamPosition sp = StreamPosition.Start;
        FromStream subscriptionStart = FromStream.Start;

        if (start.StartPosition == FromStream.End)
        {
            sp = StreamPosition.End;
            subscriptionStart = FromStream.End;
        }
        else if (start.StartPosition != FromStream.Start)
            sp = start.StartPosition.ToUInt64();

        var found = await plumber.Client.ReadOneAsync(start.Direction, streamName, sp, cancellationToken);
        StreamPosition dstPosition;
        if (found is null)
            return new (subscriptionStart,plumber.Client,streamName, userCredentials,  cancellationToken);

        var record = found.Value;
        if (start.Direction == Direction.Forwards)
        {
            dstPosition = record.Event.EventNumber + start.Count;
            subscriptionStart = FromStream.After(dstPosition);
        }
        else
        {
            ulong en = record.OriginalEventNumber.ToUInt64();
            if (en >= start.Count)
            {
                dstPosition = record.Event.EventNumber - start.Count;
                subscriptionStart = FromStream.After(dstPosition);
            }
            else subscriptionStart = FromStream.Start;
        }

        return new(subscriptionStart, plumber.Client, streamName, userCredentials, cancellationToken);
    }
    public async Task<T> WithHandler<T>(T model)
        where T : IEventHandler, ITypeRegister
    {
        return await WithHandler<T>(model, plumber.TypeHandlerRegisters.GetEventNameConverterFor<T>());
    }

    public async Task<T> WithHandler<T>(T model, TypeEventConverter func)
        where T : IEventHandler
    {
        return (T)await WithHandler((IEventHandler)model, func);
    }
    public async Task<IEventHandler> WithHandler(IEventHandler model, TypeEventConverter func)
    {
        _runner = new SubscriptionRunner(plumber, await Subscribe());
        await _runner.WithHandler(model, func);
        
        return model;
    }

    public async Task<IEventHandler> WithHandler<T>(TypeEventConverter func) where T : IEventHandler
    {
        var handler = plumber.ServiceProvider.GetService<IEventHandler<T>>() ?? (IEventHandler)plumber.ServiceProvider.GetRequiredService<T>();
        return (IEventHandler)await WithHandler(handler, func);
    }
    public async Task<IEventHandler> WithHandler<T>() where T : IEventHandler, ITypeRegister => await WithHandler<T>(plumber.TypeHandlerRegisters.GetEventNameConverterFor<T>());
    public async Task<IEventHandler> WithHandler<T>(ITypeHandlerRegisters register) where T : IEventHandler, ITypeRegister => await WithHandler<T>(register.GetEventNameConverterFor<T>());
    public async Task<IEventHandler> WithHandler<T>(T model, ITypeHandlerRegisters register) where T : IEventHandler, ITypeRegister => await WithHandler<T>(model, register.GetEventNameConverterFor<T>());
    public async Task<IEventHandler> WithSnapshotHandler<T>() where T : IEventHandler, ITypeRegister => await WithHandler<T>(new TypeHandlerRegisters((ownerType, eventType) => plumber.Conventions.SnapshotEventNameConvention(eventType)).GetEventNameConverterFor<T>());
    public async Task<IEventHandler> WithSnapshotHandler<T>(T model) where T : IEventHandler, ITypeRegister => await WithHandler<T>(model, new TypeHandlerRegisters((ownerType, eventType) => plumber.Conventions.SnapshotEventNameConvention(eventType)).GetEventNameConverterFor<T>());

    public async ValueTask DisposeAsync() => await _runner.DisposeAsync();
}

/// <summary>
/// Exception thrown when an error requires immediate application shutdown.
/// </summary>
public class FailFastException : Exception
{
    /// <summary>
    /// Initializes a new instance of the FailFastException class.
    /// </summary>
    public FailFastException()
    {

    }

    /// <summary>
    /// Initializes a new instance of the FailFastException class with a specified error message and inner exception.
    /// </summary>
    /// <param name="msg">The error message.</param>
    /// <param name="inner">The inner exception.</param>
    public FailFastException(string msg, Exception inner) : base(msg,inner)
    {
        
    }
}
class SubscriptionRunner(PlumberEngine plumber, ISubscriptionState subscription) : ISubscriptionRunner
{
    public async Task<T> WithHandler<T>(T model)
        where T : IEventHandler, ITypeRegister
    {
        return await WithHandler<T>(model, plumber.TypeHandlerRegisters.GetEventNameConverterFor<T>());
    }

    public async Task<T> WithHandler<T>(T model, TypeEventConverter func)
        where T : IEventHandler
    {
        return (T)await WithHandler((IEventHandler)model, func);
    }
    
    public Task<IEventHandler> WithHandler(IEventHandler model, TypeEventConverter func) =>
        WithHandler(model, func, null);

    /// <summary>Optionally reports the initial subscription confirmation or failure to the caller.</summary>
    internal async Task<IEventHandler> WithHandler(IEventHandler model, TypeEventConverter func, TaskCompletionSource? subscribed)
    {
        Task loop = Task.Factory.StartNew(async (_) =>
        {
            var l = plumber.Config.ServiceProvider.GetService<ILogger<SubscriptionRunner>>();
            while (!subscription.CancellationToken.IsCancellationRequested)
            {
                try
                {
                    await using var sub = subscription.Subscribe();
                    await foreach (var m in sub.Messages)
                    {
                        switch (m)
                        {
                            case StreamMessage.SubscriptionConfirmation:
                                subscribed?.TrySetResult();
                                break;
                            case StreamMessage.Event(var e):
                                await OnEvent(func, e, model);
                                subscription.Advance(e);
                                break;
                            case StreamMessage.CaughtUp:
                                l?.LogDebug($"Subscription '{subscription.StreamName}' caught up.");
                                if (model is ICaughtUpHandler cuh) await cuh.CaughtUp();
                                else l?.LogDebug($"Subscription '{subscription.StreamName}' model does not implement ICaughtUpHandler, skipping CaughtUp callback.");
                                break;
                            default: break;

                        }
                    }
                    if (subscribed is { Task.IsCompleted: false })
                        throw new InvalidOperationException("The subscription closed before confirmation.");
                }
                catch (Exception ex) when (subscribed is { Task.IsCompleted: false })
                {
                    // Startup owns the decision to use a different source. No retry loop has started.
                    subscribed.TrySetException(ex);
                    return;
                }
                catch (OperationCanceledException) when (subscription.CancellationToken.IsCancellationRequested)
                {
                    l?.LogDebug($"Subscription '{subscription.StreamName}' was canceled.");
                    return;
                }
                catch (ObjectDisposedException) when (subscription.CancellationToken.IsCancellationRequested)
                {
                    l?.LogDebug($"Subscription '{subscription.StreamName}' was canceled.");
                    return;
                }
                catch (FailFastException ex)
                {
                    l?.LogCritical(ex, $"Subscription '{subscription.StreamName}' cased app to shutdown.");
                    throw;
                }
                catch (Exception ex)
                {
                    // A cancellation or disposal raised by the transport, a gRPC timeout or a handler
                    // timeout is not the subscription's own cancellation: log and retry instead of
                    // stopping the read model for good.
                    l?.LogWarning(ex, $"Subscription '{subscription.StreamName}' was dropped. Will retry in 5sec.");
                    try
                    {
                        await Task.Delay(5000, subscription.CancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }
        }, subscription, TaskCreationOptions.LongRunning).Unwrap();

        // Observe the loop task so a fault (including FailFastException) is not silently lost.
        _ = loop.ContinueWith(t =>
        {
            var l = plumber.Config.ServiceProvider.GetService<ILogger<SubscriptionRunner>>();
            l?.LogCritical(t.Exception, "Subscription '{StreamName}' failed and stopped.",
                subscription.StreamName);
        }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return model;
    }
    private async Task OnEvent( TypeEventConverter func, ResolvedEvent e, IEventHandler model)
    {
        // A resolved link whose target event is gone (the linked stream was tombstoned/hard-deleted, or its metadata
        // truncated it away) surfaces as a ResolvedEvent with a null Event — only the Link is present. There is nothing
        // to convert or hand to the model; dereferencing e.Event.EventType below would NRE and, on a $ce-* category
        // catch-up, wedge the whole subscription in a 30s retry loop. Skip it so the reader advances past the marker.
        if (e.Event is null)
        {
            // Information, not Debug: a skip means an entire target event (a whole stream's history, on a $ce-* catch-up)
            // is being dropped from the projection — an operator watching a rebuild should SEE it without turning on debug.
            var log = plumber.Config.ServiceProvider.GetService<ILogger<SubscriptionRunner>>();
            log?.LogInformation("Subscription '{Stream}' skipped an unresolved link (deleted/tombstoned target stream) at link #{Link}.",
                subscription.StreamName, e.OriginalEventNumber);
            return;
        }

        OperationContext.ClearContext();
        var context = OperationContext.Create(Flow.EventHandler);
        using var scope = context.CreateScope();

        Type evType = null;
        context.SetStreamName(subscription.StreamName);

        // Which stored event this is, set BEFORE deserialization: an event that cannot be read reaches the
        // error-handle policy with nothing else that names it (the subscription's stream is not the event's).
        context.SetValue(OperationContextProperty.SourceStreamId, e.Event.EventStreamId);
        context.SetValue(OperationContextProperty.EventType, e.Event.EventType);
        context.SetValue(OperationContextProperty.SourceEventNumber, e.Event.EventNumber.ToInt64());

        while (!subscription.CancellationToken.IsCancellationRequested)
            try
            {
                if (!func(e.Event.EventType, out var t)) return;

                var (ev, metadata) = plumber.ReadEventData(context, e.Event, e.Link, t);

                evType = ev.GetType();
                context.SetCausationId(metadata.CausationId());
                context.SetCorrelationId(metadata.CorrelationId());
                context.SetUserId(metadata.UserId());
                context.SetHop(0);
                
                await model.Handle(metadata, ev);
                return;
            }
            catch(FailFastException ex)
            {
                var l = plumber.Config.ServiceProvider.GetService<ILogger<SubscriptionRunner>>();
                l?.LogError(ex, $"Subscription '{subscription.StreamName}' encountered unhandled exception. Most likely because of Given/Handle methods throwing exceptions. Retry in 30sec.");
                throw;
            }
            catch (Exception ex)
            {
                var l = plumber.Config.ServiceProvider.GetService<ILogger<SubscriptionRunner>>();

                l?.LogError(ex, $"Subscription '{subscription.StreamName}' encountered exception. Most likely because of Given/Handle({evType?.Name}) methods throwing exceptions. Retry in 30sec.");
                var decision = await
                    plumber.Config.HandleError(ex, context, subscription.CancellationToken);
                switch (decision)
                {
                    case ErrorHandleDecision.Retry:
                        continue;
                    case ErrorHandleDecision.Cancel:
                        throw new OperationCanceledException("Operation canceled by user.");
                    case ErrorHandleDecision.Ignore:
                        return;
                    case ErrorHandleDecision.FailFast:
                    {
                        throw new FailFastException("Fail-fast encountered. Canceling subscription and throwing unhandled exception.",ex);
                    }
                }


            }
    }
    //private async Task OnEvent(TypeEventConverter func, ResolvedEvent e, IEventHandler model)
    //{
    //    while(!subscription.CancellationToken.IsCancellationRequested)
    //    try
    //    {
    //        if (!func(e.Event.EventType, out var t)) return;

    //        var (ev, metadata) = plumber.ReadEventData(e.Event, e.Link,t);
    //        using var scope = new InvocationScope();
    //        plumber.Conventions.BuildInvocationContext(scope.Context, metadata);
    //        await model.Handle(metadata, ev);
    //        return;
    //    }
    //    catch (Exception ex)
    //    {
    //        var l = plumber.Config.ServiceProvider.GetService<ILogger<SubscriptionRunner>>();

    //        l?.LogError(ex, $"Subscription '{subscription.StreamName}' encountered unhandled exception. Most likely because of Given/Handle methods throwing exceptions. Retry in 30sec.");
    //        var decision = await
    //            plumber.Config.HandleError(ex, subscription.StreamName, subscription.CancellationToken);
    //        switch (decision)
    //        {
    //            case ErrorHandleDecision.Retry:
    //                continue;
    //            case ErrorHandleDecision.Cancel:
    //                throw new OperationCanceledException("Operation canceled by user.");
    //            case ErrorHandleDecision.Ignore:
    //                return;
    //        }


    //    }
    //}

    public async Task<IEventHandler> WithHandler<T>(TypeEventConverter func) where T : IEventHandler
    {
        var handler = plumber.ServiceProvider.GetService<IEventHandler<T>>() ?? (IEventHandler)plumber.ServiceProvider.GetRequiredService<T>();
        return (IEventHandler)await WithHandler(handler, func);
    }
    public async Task<IEventHandler> WithHandler<T>() where T : IEventHandler, ITypeRegister => await WithHandler<T>(plumber.TypeHandlerRegisters.GetEventNameConverterFor<T>());

    public async ValueTask DisposeAsync() => subscription.Dispose();

    public async Task<IEventHandler> WithHandler<T>(ITypeHandlerRegisters register) where T : IEventHandler, ITypeRegister => await WithHandler<T>(register.GetEventNameConverterFor<T>());
    public async Task<IEventHandler> WithHandler<T>(T model, ITypeHandlerRegisters register) where T : IEventHandler, ITypeRegister => await WithHandler<T>(model, register.GetEventNameConverterFor<T>());
    public async Task<IEventHandler> WithSnapshotHandler<T>() where T : IEventHandler, ITypeRegister => await WithHandler<T>(new TypeHandlerRegisters((ownerType, eventType) => plumber.Conventions.SnapshotEventNameConvention(eventType)).GetEventNameConverterFor<T>());
    public async Task<IEventHandler> WithSnapshotHandler<T>(T model) where T : IEventHandler, ITypeRegister => await WithHandler<T>(model, new TypeHandlerRegisters((ownerType, eventType) => plumber.Conventions.SnapshotEventNameConvention(eventType)).GetEventNameConverterFor<T>());

}

