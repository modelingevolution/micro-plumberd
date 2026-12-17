using FluentAssertions;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Tests.Unit.Identity;

/// <summary>
/// Persisted ids: <c>default</c> writes "" and reads back equal (skill writing-value-class § "Persisted value types").
/// </summary>
public class PermissionIdTests
{
    [Fact]
    public void PermissionId_DefaultAndParsedEmpty_AreEqualWithEqualHashAndEmptyText()
    {
        var parsed = PermissionId.Parse("");

        default(PermissionId).Should().Be(parsed);
        default(PermissionId).GetHashCode().Should().Be(parsed.GetHashCode());
        default(PermissionId).ToString().Should().BeEmpty();
    }

    [Fact]
    public void PermissionGroupId_DefaultAndParsedEmpty_AreEqualWithEqualHashAndEmptyText()
    {
        var parsed = PermissionGroupId.Parse("");

        default(PermissionGroupId).Should().Be(parsed);
        default(PermissionGroupId).GetHashCode().Should().Be(parsed.GetHashCode());
        default(PermissionGroupId).ToString().Should().BeEmpty();
    }
}
