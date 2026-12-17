using MicroPluberd.Examples.Blazor.Identity2.Components.SampleLogic;
using MicroPlumberd;
using MicroPlumberd.Services.Cron;
using MicroPlumberd.Services.Identity.Blazor.ViewModels;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPluberd.Examples.Blazor.Identity2.Components.Pages;

/// <summary>
/// The jobs page: the jobs panel, shown when the user may read the jobs, and the Start workflow key, disabled when
/// the user may not send it (epic 169 happy path 4). Each page open starts one workflow id.
/// </summary>
public sealed class JobsVm
{
    /// <summary>Creates the page over the circuit's bus and the user's permissions.</summary>
    public JobsVm(ICommandBus bus, IPermissionContext permissions, JobsPanelVm jobs)
    {
        Jobs = jobs;
        Start = new RecipientCommandInvoker(bus, permissions, Guid.NewGuid()).Create<StartWorkflow, object>();
    }

    /// <summary>The jobs table's panel.</summary>
    public JobsPanelVm Jobs { get; }

    /// <summary>Starts the workflow. Its handler declares no fault.</summary>
    public UiCommand<StartWorkflow, object> Start { get; }

    /// <summary>The Start workflow key pressed.</summary>
    public Task StartWorkflow() => Start.ExecuteAsync(new StartWorkflow { Name = "Fun" });
}

/// <summary>The jobs table's panel: it carries the access of the read model the table shows (README § "Read models: through the view model").</summary>
public sealed class JobsPanelVm(IPermissionContext permissions) : IAccessible
{
    /// <inheritdoc/>
    public Access IsAccessible { get; } = permissions.IsAccessible<JobDefinitionModel>();
}
