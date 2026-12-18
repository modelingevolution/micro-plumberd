using System.Text.Json;
using FluentAssertions;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.ReadModels;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>The roles of a user in <see cref="UserAuthorizationModel"/>: what sign-in reads as role claims
/// (<see cref="UserAuthorizationModel.IsInRole(UserIdentifier, string)"/>, <see cref="UserAuthorizationModel.GetRoleNames"/>)
/// and what the users page's ticks follow (<see cref="UserAuthorizationModel.RolesOf"/>).</summary>
public class UserAuthorizationModelTests
{
    private readonly UserAuthorizationModel _model = new();
    private readonly UserIdentifier _user = UserIdentifier.New();
    private readonly RoleIdentifier _accountant = RoleIdentifier.New();
    private readonly List<string?> _notices = [];

    public UserAuthorizationModelTests()
    {
        Fold($"Authorization-{_user}", new AuthorizationUserCreated());
        _model.RolesOf(_user).PropertyChanged += (_, e) => _notices.Add(e.PropertyName);
    }

    [Fact]
    public void RoleAdded_ThenRoleRemoved_TheUserHoldsTheRoleOnlyBetween()
    {
        Fold($"Role-{_accountant}", new RoleCreated { Name = "Accountant", NormalizedName = "ACCOUNTANT" });

        Fold($"Authorization-{_user}", new RoleAdded { RoleId = _accountant });
        HoldsAccountant().Should().BeTrue();

        Fold($"Authorization-{_user}", new RoleRemoved { RoleId = _accountant });
        HoldsNothing();
        _notices.Should().HaveCount(2);
    }

    [Fact]
    public void RoleAdded_ThenTheRoleIsDeleted_TheUserHoldsNothing()
    {
        Fold($"Role-{_accountant}", new RoleCreated { Name = "Accountant", NormalizedName = "ACCOUNTANT" });
        Fold($"Authorization-{_user}", new RoleAdded { RoleId = _accountant });

        Fold($"Role-{_accountant}", new RoleDeleted());

        HoldsNothing();
        _notices.Should().HaveCount(2);
    }

    [Fact]
    public void RoleAdded_ThenTheUserIsDeleted_TheUserHoldsNothing()
    {
        Fold($"Role-{_accountant}", new RoleCreated { Name = "Accountant", NormalizedName = "ACCOUNTANT" });
        Fold($"Authorization-{_user}", new RoleAdded { RoleId = _accountant });

        Fold($"Authorization-{_user}", new AuthorizationUserDeleted());

        HoldsNothing();
        _notices.Should().HaveCount(2);
    }

    [Fact]
    public void RoleAdded_BeforeRoleCreated_TheUserHoldsTheRoleByNameOnceItIsCreated()
    {
        Fold($"Authorization-{_user}", new RoleAdded { RoleId = _accountant });

        Fold($"Role-{_accountant}", new RoleCreated { Name = "Accountant", NormalizedName = "ACCOUNTANT" });

        HoldsAccountant().Should().BeTrue();
    }

    private bool HoldsAccountant()
    {
        _model.IsInRole(_user, "ACCOUNTANT").Should().BeTrue();
        _model.GetRoleNames(_user).Should().Equal("Accountant");
        _model.GetUsersInRole(_accountant).Should().Equal(_user);
        return _model.RolesOf(_user).Contains(_accountant);
    }

    private void HoldsNothing()
    {
        _model.IsInRole(_user, _accountant).Should().BeFalse();
        _model.GetRoleNames(_user).Should().BeEmpty();
        _model.GetUsersInRole(_accountant).Should().BeEmpty();
        _model.RolesOf(_user).Roles.Should().BeEmpty();
    }

    private void Fold(string stream, object ev) =>
        ((IEventHandler)_model).Handle(new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, stream, JsonDocument.Parse("{}").RootElement), ev)
            .GetAwaiter().GetResult();
}
