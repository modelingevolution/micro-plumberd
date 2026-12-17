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
public sealed class JobsVm : IUiCommandInvoker
{
    private readonly ICommandBus _bus;
    private readonly IPermissionContext _permissions;
    private readonly Guid _workflow = Guid.NewGuid();

    /// <summary>Creates the page over the circuit's bus and the user's permissions.</summary>
    public JobsVm(ICommandBus bus, IPermissionContext permissions, JobsPanelVm jobs)
    {
        _bus = bus;
        _permissions = permissions;
        Jobs = jobs;
        Start = this.Create<StartWorkflow, object>();
    }

    /// <summary>The jobs table's panel.</summary>
    public JobsPanelVm Jobs { get; }

    /// <summary>Starts the workflow. Its handler declares no fault.</summary>
    public UiCommand<StartWorkflow, object> Start { get; }

    /// <summary>The Start workflow key pressed.</summary>
    public Task StartWorkflow() => Start.ExecuteAsync(new StartWorkflow { Name = "Fun" });

    /// <summary>The signed-in user's permissions: the key carries the access of its command.</summary>
    IPermissionContext IUiCommandInvoker.Permissions => _permissions;

    /// <summary>Sends to the workflow of this page open, on the circuit's bus.</summary>
    async Task<bool> IUiCommandInvoker.SendAsync<TCommand>(TCommand command)
    {
        await _bus.SendAsync(_workflow, command);
        return true;
    }
}

/// <summary>The jobs table's panel: it carries the access of the read model the table shows (README § "Read models: through the view model").</summary>
public sealed class JobsPanelVm(IPermissionContext permissions) : IAccessible
{
    /// <inheritdoc/>
    public Access IsAccessible { get; } = permissions.IsAccessible<JobDefinitionModel>();
}
