using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using FluentAssertions;
using KurrentDB.Client;
using MicroPlumberd.Services;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace MicroPlumberd.Tests.Integration.Services;

[Trait("Category", "Integration")]
public class CommandOutcomeTests(EventStoreServer store) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    private readonly string _recipient = Guid.NewGuid().ToString("N");
    private readonly Guid _session = Guid.NewGuid();
    private readonly OrderedKindA _command = new();
    private readonly ICommandHandler<OrderedKindA> _handler = Substitute.For<ICommandHandler<OrderedKindA>>();
    private ServiceProvider _provider = null!;
    private PlumberEngine _engine = null!;
    private Executor _executor = null!;
    private string Stream => $">SessionOut-{_session}";

    public async Task InitializeAsync()
    {
        await store.StartInDocker();
        _provider = new ServiceCollection().AddSingleton(_handler).BuildServiceProvider();
        _engine = PlumberEngine.Create(store.GetEventStoreSettings(), config => config.ServiceProvider = _provider);
        _executor = new Executor(_engine);
    }

    private async Task Handle(OrderedKindA command)
    {
        var context = OperationContext.Create(Flow.CommandHandler);
        using var scope = context.CreateScope();
        var metadata = JsonSerializer.SerializeToElement(new { RecipientId = _recipient, SessionId = _session });
        await _executor.Handle(new Metadata(_session, command.Id, 0, null, $">SessionIn-{_session}", metadata), command);
    }

    private async Task<KurrentDB.Client.EventRecord> OnlyOutcome()
    {
        var events = _engine.Client.ReadStreamAsync(Direction.Forwards, Stream, StreamPosition.Start);
        return (await events.SingleAsync()).Event;
    }

    [Fact]
    public async Task Given_one_failed_append_when_the_command_succeeds_then_only_the_outcome_is_retried()
    {
        _executor.Failures.Enqueue(new IOException("write failed"));

        await Handle(_command);

        await _handler.Received(1).Execute(_recipient, _command);
        _executor.Attempts.Should().HaveCount(2);
        var outcome = await OnlyOutcome();
        _executor.Attempts.Should().OnlyContain(id => id == outcome.EventId);
        outcome.EventType.Should().Be("OrderedKindAExecuted");
        JsonSerializer.Deserialize<CommandExecuted>(outcome.Data.Span)!.CommandId.Should().Be(_command.Id);
    }

    [Fact]
    public async Task Given_a_lost_acknowledgement_when_the_same_id_is_appended_twice_then_the_store_contains_one_event()
    {
        _executor.LoseFirstAcknowledgement = true;

        await Handle(_command);

        await _handler.Received(1).Execute(_recipient, _command);
        var outcome = await OnlyOutcome();
        _executor.Attempts.Should().Equal(outcome.EventId, outcome.EventId);
        _executor.CompletedWrites.Should().Be(2);
        outcome.EventType.Should().Be("OrderedKindAExecuted");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Given_two_failed_appends_then_the_whole_call_is_reported_and_the_next_command_runs(bool handlerFails)
    {
        var handlerError = new InvalidOperationException("handler rejected the command");
        if (handlerFails)
            _handler.Execute(_recipient, _command).Returns(Task.FromException<object?>(handlerError));
        var lastError = new IOException("second write failed", new TimeoutException("no reply"));
        _executor.Failures.Enqueue(new IOException("first write failed"));
        _executor.Failures.Enqueue(lastError);
        await Handle(_command);

        await _handler.Received(1).Execute(_recipient, _command);
        _executor.Attempts.Should().HaveCount(2);
        _executor.Attempts[1].Should().Be(_executor.Attempts[0]);
        var report = _executor.Errors.Should().ContainSingle().Subject;
        report.Should().Contain(typeof(OrderedKindA).FullName!).And.Contain(_command.Id.ToString())
            .And.Contain(_recipient).And.Contain($"session {_session}").And.Contain(nameof(OrderedKindsCommandHandler))
            .And.Contain(handlerFails ? nameof(CommandFailed) : nameof(CommandExecuted))
            .And.Contain(Stream).And.Contain(lastError.ToString());
        if (handlerFails) report.Should().Contain(handlerError.ToString());

        var next = new OrderedKindA();
        await Handle(next);

        await _handler.Received(1).Execute(_recipient, next);
        var outcome = await OnlyOutcome();
        outcome.EventType.Should().Be("OrderedKindAExecuted");
        JsonSerializer.Deserialize<CommandExecuted>(outcome.Data.Span)!.CommandId.Should().Be(next.Id);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(409)]
    [InlineData(500)]
    public async Task Given_a_throwing_handler_when_handled_then_one_failure_preserves_the_error(int code)
    {
        Exception error = code switch
        {
            400 => new ValidationException("invalid"),
            403 => new FaultException("denied", code),
            409 => new FaultException<WorkFault>("conflict", new WorkFault("taken"), code),
            _ => new InvalidOperationException("unexpected")
        };
        _handler.Execute(_recipient, _command).Returns(Task.FromException<object?>(error));

        await Handle(_command);

        await _handler.Received(1).Execute(_recipient, _command);
        _executor.Attempts.Should().ContainSingle();
        var outcome = await OnlyOutcome();
        outcome.EventType.Should().Be(code == 409 ? "OrderedKindAFailed<WorkFault>" : "OrderedKindAFailed");
        var failure = JsonSerializer.Deserialize<CommandFailed>(outcome.Data.Span)!;
        failure.CommandId.Should().Be(_command.Id);
        failure.Code.Should().Be((HttpStatusCode)code);
        failure.Message.Should().Be(error.Message);
        if (code == 409)
            JsonSerializer.Deserialize<CommandFailed<WorkFault>>(outcome.Data.Span)!.Fault.Should().Be(new WorkFault("taken"));
    }

    private sealed class Executor : CommandHandlerSingletonExecutor<OrderedKindsCommandHandler>
    {
        private readonly ErrorLog _log;

        public Executor(PlumberEngine engine) : this(engine, new ErrorLog()) { }

        private Executor(PlumberEngine engine, ErrorLog log) : base(engine, log) => _log = log;

        /// <summary>Every Error line the executor logged: its message, then each exception it carried.</summary>
        public IReadOnlyList<string> Errors => _log.Lines;

        public Queue<Exception> Failures { get; } = new();
        public List<Uuid> Attempts { get; } = new();
        public bool LoseFirstAcknowledgement { get; set; }
        public int CompletedWrites { get; private set; }

        protected override async Task AppendOutcome(string stream, EventData data)
        {
            Attempts.Add(data.EventId);
            if (Failures.TryDequeue(out var error)) throw error;
            await base.AppendOutcome(stream, data);
            CompletedWrites++;
            if (LoseFirstAcknowledgement && CompletedWrites == 1) throw new IOException("reply lost");
        }
    }

    private sealed class ErrorLog : ILogger<CommandHandlerSingletonExecutor<OrderedKindsCommandHandler>>
    {
        public List<string> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel != LogLevel.Error) return;
            var carried = exception is AggregateException all ? all.InnerExceptions : exception is null ? [] : [exception];
            Lines.Add(string.Join('\n', carried.Select(e => e.ToString()).Prepend(formatter(state, exception))));
        }
    }

    public async Task DisposeAsync()
    {
        await _engine.Client.DisposeAsync();
        await _engine.PersistentSubscriptionClient.DisposeAsync();
        await _engine.ProjectionManagementClient.DisposeAsync();
        await _provider.DisposeAsync();
    }
}
