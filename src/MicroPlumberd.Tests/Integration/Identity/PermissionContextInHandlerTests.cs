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

        await Door(host, _holder).SendAsync(holder, new ProbeOuter());
        await Door(host, _other).SendAsync(other, new ProbeOuter());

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

        await Door(host, _holder).SendAsync(holder, new ProbeDirect());
        await Door(host, _other).SendAsync(other, new ProbeDirect());

        HandlerStepLog.ReadWhat(holder).Should().Equal("direct:True");
        HandlerStepLog.ReadWhat(other).Should().Equal("direct:False");
        await host.StopAsync();
    }

    [Fact]
    public async Task ADoorsContext_AnswersForTheDoorsUser_EvenInsideTheAsyncFlowOfAHandler()
    {
        using var host = await Start();
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<DoorUser>().Id = _other.ToString();
        var permissions = scope.ServiceProvider.GetRequiredService<IPermissionContext>();

        // As when a read model's Given notifies a circuit's view-model: the ambient context is a handler's, with a user
        // who holds the permission; the view-model's context is the circuit's.
        using var handled = OperationContext.GetOrCreate(Flow.EventHandler);
        handled.Context.SetUserId(_holder.ToString()).SetHop(0);

        permissions.IsAccessible<ApproveProbe>().IsGranted.Should().BeFalse();
        await host.StopAsync();
    }

    private static ICommandBus Door(IHost host, UserIdentifier user)
    {
        var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<DoorUser>().Id = user.ToString();
        return scope.ServiceProvider.GetRequiredService<ICommandBus>();
    }

    /// <summary>Both users may send the probes; only the holder holds <see cref="ApproveProbe"/>.</summary>
    private async Task<IHost> Start()
    {
        var host = Host.CreateDefaultBuilder()
            .ConfigureServices(s =>
            {
                s.AddTestApp(eventStore.GetEventStoreSettings());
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
