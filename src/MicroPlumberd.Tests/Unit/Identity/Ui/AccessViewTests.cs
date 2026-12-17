using Bunit;
using FluentAssertions;
using MicroPlumberd.Services.Identity.Blazor.Components;
using MicroPlumberd.Services.Identity.Permissions;
using Xunit;

namespace MicroPlumberd.Tests.Unit.Identity.Ui;

/// <summary>Epic 169 README § "&lt;AccessView&gt;: one component, one parameter": without access the content is not rendered.</summary>
public sealed class AccessViewTests : IDisposable
{
    private readonly TestContext _ctx = new();

    public void Dispose() => _ctx.Dispose();

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Renders_its_content_only_with_access(bool granted, int panels)
    {
        var view = _ctx.RenderComponent<AccessView>(ps => ps
            .Add(v => v.Source, new Access(granted))
            .AddChildContent("<section data-testid=\"panel\">jobs</section>"));

        view.FindAll("[data-testid=panel]").Should().HaveCount(panels);
    }
}
