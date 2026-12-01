using Microsoft.AspNetCore.Components;
using Punkartuchera.UI.Components;

namespace Punkartuchera.UI.Tests;

public class BetaNoticeTests : UiTestContext
{
    [Fact]
    public void Shows_the_first_time_and_goes_away_when_dismissed()
    {
        SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
        var notice = Render<BetaNotice>();

        notice.WaitForAssertion(() => Assert.Contains("esto es una beta", notice.Markup, StringComparison.Ordinal));
        notice.Find("button").Click();

        Assert.Empty(notice.FindAll("aside"));
        Assert.Equal("beta-vista", JSInterop.VerifyInvoke("setFlag").Arguments.Single());
    }

    [Fact]
    public void Stays_hidden_once_dismissed()
    {
        SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
        JSInterop.SetupModule("./_content/Punkartuchera.UI/js/punkPrefs.js").Setup<bool>("hasFlag", "beta-vista").SetResult(true);

        var notice = Render<BetaNotice>();

        Assert.Empty(notice.FindAll("aside"));
    }

    [Fact]
    public void Is_not_part_of_prerendered_pages()
    {
        SetRendererInfo(new RendererInfo("Static", isInteractive: false));
        var notice = Render<BetaNotice>();

        Assert.Empty(notice.FindAll("aside"));
    }
}
