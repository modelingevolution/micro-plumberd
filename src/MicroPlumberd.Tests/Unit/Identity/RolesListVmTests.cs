using System.Text.Json;
using Bunit;
using FluentAssertions;
using MicroPlumberd.Services;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.Blazor;
using MicroPlumberd.Services.Identity.Blazor.Components.Roles;
using MicroPlumberd.Services.Identity.Permissions;
using MicroPlumberd.Services.Identity.ReadModels;
using MicroPlumberd.Services.Identity.Roles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using MudBlazor.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>The roles list: rows follow the roles read model; Add, Edit and Delete send one command each to the role.</summary>
public class RolesListVmTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly IServiceScope _scope;
    private readonly RoleIdentifier _clerk = RoleIdentifier.New();
    private readonly RoleIdentifier _adminRole = RoleIdentifier.New();
    private readonly UserIdentifier _admin = new(Guid.NewGuid());
    private readonly ICommandBus _bus = Substitute.For<ICommandBus>();
    private readonly RolesModel _roles;
    private readonly RolesListVm _list;

    public RolesListVmTests()
    {
        // The product's registrations; only the circuit's bus is a substitute.
        var services = new ServiceCollection();
        services.AddTestApp(PermissionTestServices.NoStore);
        services.AddPlumberdIdentity((_, _) => Task.FromResult(_admin.ToString()), _ => new ValueTask<Flow>(Flow.Component));
        services.AddRolesList();
        services.AddScoped(_ => _bus);
        _services = services.BuildServiceProvider();
        _roles = _services.GetRequiredService<RolesModel>();
        Fold(_roles, $"Role-{_clerk}", new RoleCreated { Name = "Clerk", NormalizedName = "CLERK" });
        var permissions = _services.GetRequiredService<EffectivePermissionsModel>();
        Fold(permissions, $"Authorization-{_admin}", new RoleAdded { RoleId = _adminRole });
        foreach (var command in new[] { typeof(CreateRole), typeof(RenameRole), typeof(DeleteRole) })
            Fold(permissions, $"Role-{_adminRole}", new PermissionGranted { Permission = PermissionId.Of(command) });
        _scope = _services.CreateScope();
        _list = _scope.ServiceProvider.GetRequiredService<RolesListVm>();
    }

    [Fact]
    public void Rows_FollowTheReadModel_AnAddedARenamedAndADeletedRole()
    {
        _list.Rows.Select(r => r.Name).Should().Equal("Clerk");
        var other = RoleIdentifier.New();

        Fold(_roles, $"Role-{other}", new RoleCreated { Name = "Driver", NormalizedName = "DRIVER" });
        Fold(_roles, $"Role-{_clerk}", new RoleNameChanged { Name = "Clerk 2", NormalizedName = "CLERK 2" });
        _list.Rows.Select(r => r.Name).Should().Equal("Clerk 2", "Driver");

        Fold(_roles, $"Role-{_clerk}", new RoleDeleted());
        _list.Rows.Select(r => r.Name).Should().Equal("Driver");
    }

    [Fact]
    public async Task AddRole_SendsCreateRoleToTheIdMintedAtOpen_KeepsItForARetry_AndClosesWhenStored()
    {
        _list.Add.Open();
        _list.Add.Name = "Clerk";
        _bus.SendAsync(Arg.Any<object>(), Arg.Any<CreateRole>(), Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new FaultException<RoleRefused>(new RoleRefused(["DuplicateRoleName"], "Clerk"), 409)), Task.CompletedTask);

        await _list.Add.Confirm();

        _list.Add.Asking.Should().BeTrue();
        _list.Add.Create.Fault!.Codes.Should().Equal("DuplicateRoleName");
        _list.Add.Error.Should().Be("Role name 'Clerk' is already taken.");

        _list.Add.Name = "Driver";
        await _list.Add.Confirm();

        _list.Add.Asking.Should().BeFalse();
        var sends = _bus.ReceivedCalls().Select(c => c.GetArguments()).ToList();
        sends.Should().HaveCount(2);
        sends[1][0].Should().BeOfType<RoleIdentifier>().And.Be(sends[0][0], "a retry goes to the id minted when the dialog opened");
        ((CreateRole)sends[1][1]!).Name.Should().Be("Driver");
    }

    [Fact]
    public async Task EditAndDelete_OpenForTheirRow_AndSendToThatRole()
    {
        var row = _list.Rows.Single();

        row.Rename();
        _list.Rename.Name.Should().Be("Clerk");
        _list.Rename.Name = "Clerk 2";
        await _list.Rename.Confirm();
        row.Delete();
        _list.Delete.RoleName.Should().Be("Clerk");
        await _list.Delete.Confirm();

        await _bus.Received(1).SendAsync(_clerk, Arg.Is<RenameRole>(c => c.Name == "Clerk 2"),
            Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        await _bus.Received(1).SendAsync(_clerk, Arg.Any<DeleteRole>(), Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
        (_list.Rename.Asking, _list.Delete.Asking).Should().Be((false, false));
    }

    [Fact]
    public void ARenderedList_FollowsARenameAndADelete_WithoutAReload_AndItsEditKeyOpensTheDialogForIt()
    {
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddMudServices();
        var view = ctx.Render(b =>
        {
            b.OpenComponent<MudBlazor.MudPopoverProvider>(0);
            b.CloseComponent();
            b.OpenComponent<RolesList>(1);
            b.AddAttribute(2, nameof(RolesList.Vm), _list);
            b.CloseComponent();
        });
        view.FindAll("[data-testid=edit-role]").Should().HaveCount(1);

        view.Find("[data-testid=edit-role]").Click();
        _list.Rename.Asking.Should().BeTrue();
        _list.Rename.Name.Should().Be("Clerk");

        view.InvokeAsync(() => Fold(_roles, $"Role-{_clerk}", new RoleNameChanged { Name = "Clerk 2", NormalizedName = "CLERK 2" })).GetAwaiter().GetResult();
        view.WaitForAssertion(() => view.Markup.Should().Contain("Clerk 2"));

        view.InvokeAsync(() => Fold(_roles, $"Role-{_clerk}", new RoleDeleted())).GetAwaiter().GetResult();
        view.WaitForAssertion(() => view.Markup.Should().Contain("No roles found."));
    }

    [Fact]
    public void ARefusal_IsShownInTheWordsOfItsCode_WithTheRoleName_AndACodeWithoutWordsAsTheCode()
    {
        var texts = _services.GetRequiredService<IStringLocalizer<RoleRefusals>>();

        RoleRefusals.Of(texts, new RoleRefused(["DuplicateRoleName"], "Clerk")).Should().Be("Role name 'Clerk' is already taken.");
        RoleRefusals.Of(texts, new RoleRefused(["RoleNotFound"], "ro-1")).Should().Be("RoleNotFound");
    }

    private static void Fold(object model, string stream, object ev) =>
        ((IEventHandler)model).Handle(new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, stream, JsonDocument.Parse("{}").RootElement), ev)
            .GetAwaiter().GetResult();

    public void Dispose()
    {
        _scope.Dispose();
        _services.Dispose();
    }
}
