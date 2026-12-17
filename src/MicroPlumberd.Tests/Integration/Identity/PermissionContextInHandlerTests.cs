using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Testing;
using MicroPlumberd.Tests.App.Srv;
using MicroPlumberd.Tests.Unit.Identity;
using MicroPlumberd.Tests.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MicroPlumberd.Tests.Integration.Identity;

/// <summary>
/// <see cref="IPermissionContext"/> in a command handler answers for the command's sender, as it answers for the signed-in
/// user in a view-model; a door's context answers for the door's user.
/// </summary>
[TestCategory("Integration")]
public class PermissionContextInHandlerTests(EventStoreServer eventStore) : IClassFixture<EventStoreServer>, IAsyncLifetime
{
    /// <summary>Who is signed in at the door: set in a door's scope, empty in a handler's (as a circuit's user is).</summary>
    private sealed class DoorUser { public string? Id { get; set; } }

    private readonly UserIdentifier _holder = UserIdentifier.New();     // holds ApproveProbe
    private readonly UserIdentifier _other = UserIdentifier.New();      // holds the probe commands only

    public async Task InitializeAsync() => await eventStore.StartInDocker(inMemory: true);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task OnTheStorePath_AHandlerAnswersForTheSender_AndANestedHandlerForTheOriginalSender()
    {
        using var host = await Start();
        var holder = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();

        await Send(host, _holder, holder, new ProbeOuter());
        await Send(host, _other, other, new ProbeOuter());

        HandlerStepLog.ReadWhat(holder).Should().Equal("outer:True", "inner:True");
        HandlerStepLog.ReadWhat(other).Should().Equal("outer:False", "inner:False");
        await host.StopAsync();
    }

    [Fact]
    public async Task OnTheDirectPath_AHandlerAnswersForTheSender()
    {
        using var host = await Start();
        var holder = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();

        await Send(host, _holder, holder, new ProbeDirect());
        await Send(host, _other, other, new ProbeDirect());

        HandlerStepLog.ReadWhat(holder).Should().Equal("direct:True");
        HandlerStepLog.ReadWhat(other).Should().Equal("direct:False");
        await host.StopAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADoorsContext_AnswersForTheDoorsUser_EvenInsideTheAsyncFlowOfAHandler(bool doorUserHoldsIt)
    {
        using var host = await Start();
        AnswersForTheDoorsUser(host, doorUserHoldsIt);
        await host.StopAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithASingletonBus_ADoorsContext_AnswersForTheDoorsUser_EvenInsideTheAsyncFlowOfAHandler(bool doorUserHoldsIt)
    {
        using var host = await Start(scopedCommandBus: false);
        AnswersForTheDoorsUser(host, doorUserHoldsIt);
        await host.StopAsync();
    }

    /// <summary>
    /// As when a read model's Given notifies a circuit's view-model: the ambient context is a handler's, the view-model's
    /// context is the circuit's. One of the two users holds the permission; the answer is the door user's.
    /// </summary>
    private void AnswersForTheDoorsUser(IHost host, bool doorUserHoldsIt)
    {
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<DoorUser>().Id = (doorUserHoldsIt ? _holder : _other).ToString();
        var permissions = scope.ServiceProvider.GetRequiredService<IPermissionContext>();

        using var handled = OperationContext.GetOrCreate(Flow.EventHandler);
        handled.Context.SetUserId((doorUserHoldsIt ? _other : _holder).ToString()).SetHop(0);

        permissions.IsAccessible<ApproveProbe>().IsGranted.Should().Be(doorUserHoldsIt);
    }

    /// <summary>Sends from a door whose signed-in user is <paramref name="user"/>.</summary>
    private static async Task Send(IHost host, UserIdentifier user, string recipient, object command)
    {
        await using var door = host.Services.CreateAsyncScope();
        door.ServiceProvider.GetRequiredService<DoorUser>().Id = user.ToString();
        await door.ServiceProvider.GetRequiredService<ICommandBus>().SendAsync(recipient, command);
    }

    /// <summary>Both users may send the probes; only the holder holds <see cref="ApproveProbe"/>.</summary>
    private async Task<IHost> Start(bool scopedCommandBus = true)
    {
        var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings(), scopedCommandBus: scopedCommandBus);
                s.AddScopedCommandHandler<PermissionProbeHandler>();
                s.AddScoped<DoorUser>();
                s.AddPlumberdIdentity((sp, _) => Task.FromResult(sp.GetRequiredService<DoorUser>().Id!));
                s.AddDataProtection();
            })
            .Build();
        await host.StartAsync();
        var plumber = host.Services.GetRequiredService<IPlumberInstance>();
        var senders = RoleIdentifier.New();
        var probes = RoleAggregate.Create(senders, "Senders", "SENDERS");
        probes.Grant(PermissionId.Of<ProbeOuter>());
        probes.Grant(PermissionId.Of<ProbeDirect>());
        await plumber.SaveNew(probes);
        var approvers = RoleIdentifier.New();
        var approve = RoleAggregate.Create(approvers, "Approvers", "APPROVERS");
        approve.Grant(PermissionId.Of<ApproveProbe>());
        await plumber.SaveNew(approve);
        var holder = AuthorizationUserAggregate.Create(_holder);
        holder.AddRole(senders);
        holder.AddRole(approvers);
        await plumber.SaveNew(holder);
        var other = AuthorizationUserAggregate.Create(_other);
        other.AddRole(senders);
        await plumber.SaveNew(other);
        var permissions = host.Services.GetRequiredService<EffectivePermissionsModel>();
        await Until(() => permissions.For(_holder, PermissionId.Of<ApproveProbe>()).IsGranted
                          && permissions.For(_other, PermissionId.Of<ProbeDirect>()).IsGranted);
        return host;
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            DateTime.UtcNow.Should().BeBefore(deadline);
            await Task.Delay(100);
        }
    }
}
