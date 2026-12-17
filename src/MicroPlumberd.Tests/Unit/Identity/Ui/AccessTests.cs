using FluentAssertions;
using MicroPlumberd.Services.Identity.Permissions;

namespace MicroPlumberd.Tests.Unit.Identity.Ui;

/// <summary>Access is itself IAccessible, and prints only whether it is granted.</summary>
public class AccessTests
{
    [Fact]
    public void ToString_PrintsIsGranted()
    {
        new Access(true).ToString().Should().Be("Access { IsGranted = True }");
        ((IAccessible)new Access(false)).IsAccessible.IsGranted.Should().BeFalse();
    }
}
