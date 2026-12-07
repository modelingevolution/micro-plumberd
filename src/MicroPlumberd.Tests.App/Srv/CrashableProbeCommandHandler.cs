using MicroPlumberd.Services;

namespace MicroPlumberd.Tests.App.Srv;

/// <summary>Where <see cref="CrashableProbeCommandHandler"/> records its business effects: one line per call, in a file that outlives
/// the process (the crash tests kill the process and then read it).</summary>
public sealed record CrashableProbeEffects(string File);

/// <summary>
/// The probe handler of the crash tests' child process (MicroPlumberd.Tests.HandlerHost): every call appends its Index to the effects
/// file, then a command with a NEGATIVE Index never returns, so the test can kill the process after the effect and before the result.
/// </summary>
[CommandHandler]
public partial class CrashableProbeCommandHandler(CrashableProbeEffects effects)
{
    public Task Handle(string id, GuaranteeProbeA cmd) => Call(cmd.Index);
    public Task Handle(string id, GuaranteeProbeB cmd) => Call(cmd.Index);
    public Task Handle(string id, GuaranteeProbeC cmd) => Call(cmd.Index);
    public Task Handle(string id, GuaranteeProbeD cmd) => Call(cmd.Index);

    private Task Call(int index)
    {
        File.AppendAllText(effects.File, $"{index}{Environment.NewLine}");
        return index < 0 ? Task.Delay(Timeout.Infinite) : Task.CompletedTask;
    }
}
