using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Tests.App.Srv;

/// <summary>Sent from a door; its handler logs what the sender may do, then sends <see cref="ProbeInner"/>.</summary>
public record ProbeOuter { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Sent by the handler of <see cref="ProbeOuter"/> (hop 1); its handler logs what the original sender may do.</summary>
public record ProbeInner { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Sent from a door, handled in the sender's call; its handler logs what the sender may do.</summary>
[DirectHandlerInvocation]
public record ProbeDirect { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>A permission the test grants or not: a command nobody sends.</summary>
public record ApproveProbe { public Guid Id { get; init; } = Guid.NewGuid(); }

/// <summary>Each handler asks <see cref="IPermissionContext"/>, as a view-model does, and logs the answer.</summary>
[CommandHandler]
public partial class PermissionProbeHandler(IPermissionContext permissions, ICommandBus bus)
{
    public async Task Handle(string id, ProbeOuter cmd)
    {
        Log(id, "outer");
        await bus.SendAsync(id, new ProbeInner());
    }

    public Task Handle(string id, ProbeInner cmd) { Log(id, "inner"); return Task.CompletedTask; }
    public Task Handle(string id, ProbeDirect cmd) { Log(id, "direct"); return Task.CompletedTask; }
    public Task Handle(string id, ApproveProbe cmd) => Task.CompletedTask;

    private void Log(string id, string what) =>
        HandlerStepLog.Write(id, new HandlerStep($"{what}:{permissions.IsAccessible<ApproveProbe>().IsGranted}", Guid.Empty));
}
