using System.Text.Json;
using FluentAssertions;
using MicroPlumberd.Services.Identity;
using MicroPlumberd.Services.Identity.Aggregates;
using MicroPlumberd.Services.Identity.ReadModels;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>An account is written to two streams, its profile and its identity. The stream the model reads may hold their events in either order.</summary>
public class UsersModelTests
{
    private readonly UserIdentifier _user = new(Guid.NewGuid());
    private readonly UsersModel _users = new();

    [Fact]
    public void ThePasswordAndLockout_StoredBeforeTheProfile_AreTheUsers()
    {
        Fold("created");

        _users.GetById(_user).Should().BeNull("an account is shown once its profile is read");
        _users.GetAllUsers().Should().BeEmpty();
        _users.Items.Should().BeEmpty();

        Fold("profile");

        var user = _users.GetByNormalizedUserName("CLERK");
        user.PasswordHash.Should().Be("first");
        user.LockoutEnabled.Should().BeTrue();
        user.Id.Should().Be(_user.ToString());
        _users.GetById(_user).Should().BeSameAs(user);
        _users.GetByNormalizedEmail("CLERK@EXAMPLE.COM").Should().BeSameAs(user);
        _users.Items.Should().Equal(user);
    }

    [Theory]
    [InlineData("profile", "created", "changed")]
    [InlineData("profile", "changed", "created")]
    [InlineData("created", "profile", "changed")]
    [InlineData("created", "changed", "profile")]
    [InlineData("changed", "profile", "created")]
    [InlineData("changed", "created", "profile")]
    public void AChangedPassword_IsTheUsers_InWhicheverOrderTheEventsAreStored(params string[] stored)
    {
        foreach (var ev in stored) Fold(ev);

        var user = _users.GetById(_user);
        user.PasswordHash.Should().Be("second");
        user.LockoutEnabled.Should().BeTrue();
    }

    private void Fold(string ev)
    {
        (string Stream, object Event) stored = ev switch
        {
            "profile" => ("UserProfile", new UserProfileCreated
                { UserName = "clerk", NormalizedUserName = "CLERK", Email = "clerk@example.com", NormalizedEmail = "CLERK@EXAMPLE.COM" }),
            "created" => ("Identity", new IdentityUserCreated { PasswordHash = "first", LockoutEnabled = true }),
            _ => ("Identity", new PasswordChanged { PasswordHash = "second" }),
        };
        ((IEventHandler)_users).Handle(new Metadata(Guid.NewGuid(), Guid.NewGuid(), 0, null, $"{stored.Stream}-{_user}",
            JsonDocument.Parse("{}").RootElement), stored.Event).GetAwaiter().GetResult();
    }
}
