using Microsoft.AspNetCore.Components;
using Punkartuchera.UI.Components;
using Punkartuchera.UI.Services;

namespace Punkartuchera.UI.Tests;

public class InstallNoticeTests : UiTestContext
{
    private const string Prefs = "./_content/Punkartuchera.UI/js/punkPrefs.js";
    private const string InstallJs = "./_content/Punkartuchera.UI/js/punkInstall.js";

    private static readonly InstallState Installable = new(Standalone: false, CanPrompt: true, Ios: false);
    private static readonly InstallState Iphone = new(Standalone: false, CanPrompt: false, Ios: true);
    private static readonly InstallState IphoneInApp = new(Standalone: false, CanPrompt: false, Ios: true, InApp: true);
    private static readonly InstallState Installed = new(Standalone: true, CanPrompt: false, Ios: true);

    private BunitJSModuleInterop Setup(InstallState state, bool betaSeen = true, string? snoozedUntil = null)
    {
        SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
        var prefs = JSInterop.SetupModule(Prefs);
        prefs.Setup<bool>("hasFlag", "beta-vista").SetResult(betaSeen);
        prefs.Setup<string?>("getValue", AppInstall.SnoozeFlag).SetResult(snoozedUntil);
        var install = JSInterop.SetupModule(InstallJs);
        install.Setup<InstallState?>("state").SetResult(state);
        return install;
    }

    [Theory]
    [InlineData(false, false, false, InstallOffer.None)]
    [InlineData(false, true, false, InstallOffer.Prompt)]
    [InlineData(false, false, true, InstallOffer.IosSteps)]
    [InlineData(true, true, true, InstallOffer.None)]
    public void Offers_the_browser_prompt_or_the_iphone_steps_unless_installed(bool standalone, bool canPrompt, bool ios, InstallOffer expected) =>
        Assert.Equal(expected, AppInstall.OfferFor(new InstallState(standalone, canPrompt, ios)));

    [Theory]
    [InlineData(false, true, InstallOffer.OpenInSafari)]
    [InlineData(true, true, InstallOffer.None)]
    [InlineData(false, false, InstallOffer.None)]
    public void Sends_to_safari_from_a_browser_inside_another_app(bool standalone, bool ios, InstallOffer expected) =>
        Assert.Equal(expected, AppInstall.OfferFor(new InstallState(standalone, CanPrompt: false, ios, InApp: true)));

    [Fact]
    public void Shows_a_button_that_opens_the_browser_install_prompt()
    {
        var install = Setup(Installable);
        install.Setup<string?>("prompt").SetResult("accepted");

        var notice = Render<InstallNotice>();
        notice.WaitForAssertion(() => notice.Find("aside"));
        notice.Find("button.btn--primary").Click();

        install.VerifyInvoke("prompt");
        Assert.Empty(notice.FindAll("aside"));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "setValue");
    }

    [Fact]
    public void Rejecting_the_browser_prompt_hides_it_for_30_days()
    {
        var install = Setup(Installable);
        install.Setup<string?>("prompt").SetResult("dismissed");

        var notice = Render<InstallNotice>();
        notice.WaitForAssertion(() => notice.Find("aside"));
        notice.Find("button.btn--primary").Click();

        Assert.Empty(notice.FindAll("aside"));
        AssertSnoozedFor30Days();
    }

    [Fact]
    public void Shows_the_steps_on_iphone()
    {
        Setup(Iphone);

        var notice = Render<InstallNotice>();

        notice.WaitForAssertion(() => Assert.Contains("Añadir a pantalla de inicio", notice.Markup, StringComparison.Ordinal));
        Assert.Contains("Ver más", notice.Markup, StringComparison.Ordinal);
        Assert.Contains("···", notice.Markup, StringComparison.Ordinal);
        Assert.Contains("Safari", notice.Markup, StringComparison.Ordinal);
        Assert.Empty(notice.FindAll("button.btn--primary"));
    }

    [Fact]
    public void Inside_another_app_on_iphone_only_asks_to_open_it_in_safari()
    {
        Setup(IphoneInApp);

        var notice = Render<InstallNotice>();

        notice.WaitForAssertion(() => Assert.Contains("Ábrela en Safari para instalarla", notice.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Añadir a pantalla de inicio", notice.Markup, StringComparison.Ordinal);
        Assert.Empty(notice.FindAll("button.btn--primary"));
    }

    [Fact]
    public void Not_now_hides_it_for_30_days()
    {
        Setup(Installable);

        var notice = Render<InstallNotice>();
        notice.WaitForAssertion(() => notice.Find("aside"));
        notice.Find("button.btn--ghost").Click();

        Assert.Empty(notice.FindAll("aside"));
        AssertSnoozedFor30Days();
    }

    [Fact]
    public void Stays_hidden_while_snoozed_and_comes_back_afterwards()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.False(AppInstall.ShowNotice(Installable, betaPending: false, now.AddDays(1), now));
        Assert.True(AppInstall.ShowNotice(Installable, betaPending: false, now.AddDays(-1), now));

        Setup(Installable, snoozedUntil: now.AddDays(10).ToString("O"));
        var notice = Render<InstallNotice>();

        Assert.Empty(notice.FindAll("aside"));
    }

    [Fact]
    public void Never_shows_with_the_app_installed()
    {
        Setup(Installed);

        var notice = Render<InstallNotice>();

        Assert.Empty(notice.FindAll("aside"));
    }

    [Fact]
    public void Waits_for_the_next_visit_when_the_beta_notice_is_showing()
    {
        Setup(Installable, betaSeen: false);

        var notice = Render<InstallNotice>();

        Assert.Empty(notice.FindAll("aside"));
    }

    [Fact]
    public void Appears_when_the_browser_allows_installing_later()
    {
        Setup(InstallState.Unknown);
        var notice = Render<InstallNotice>();
        Assert.Empty(notice.FindAll("aside"));

        Get<AppInstall>().OnInstallChanged(Installable);

        notice.WaitForAssertion(() => notice.Find("aside"));
    }

    [Fact]
    public void Is_not_part_of_prerendered_pages()
    {
        SetRendererInfo(new RendererInfo("Static", isInteractive: false));

        var notice = Render<InstallNotice>();

        Assert.Empty(notice.FindAll("aside"));
    }

    [Fact]
    public void User_page_section_offers_the_button_and_hides_once_installed()
    {
        Setup(Installable);
        var section = Render<InstallSection>();
        section.WaitForAssertion(() => section.Find("button.btn--primary"));

        Get<AppInstall>().OnInstallChanged(Installed);

        section.WaitForAssertion(() => Assert.Empty(section.FindAll("section")));
    }

    [Fact]
    public void User_page_section_shows_the_iphone_steps()
    {
        Setup(Iphone);

        var section = Render<InstallSection>();

        section.WaitForAssertion(() => Assert.Contains("Añadir a pantalla de inicio", section.Markup, StringComparison.Ordinal));
        Assert.Contains("Ver más", section.Markup, StringComparison.Ordinal);
        Assert.Contains("Safari", section.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void User_page_section_asks_to_open_it_in_safari_inside_another_app()
    {
        Setup(IphoneInApp);

        var section = Render<InstallSection>();

        section.WaitForAssertion(() => Assert.Contains("Ábrela en Safari para instalarla", section.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Añadir a pantalla de inicio", section.Markup, StringComparison.Ordinal);
    }

    private void AssertSnoozedFor30Days()
    {
        var call = JSInterop.VerifyInvoke("setValue");
        Assert.Equal(AppInstall.SnoozeFlag, call.Arguments[0]);
        var until = DateTimeOffset.Parse((string)call.Arguments[1]!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(until - DateTimeOffset.UtcNow, TimeSpan.FromDays(29.9), TimeSpan.FromDays(30));
    }
}
