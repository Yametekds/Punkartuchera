using Microsoft.AspNetCore.Components;
using Punkartuchera.UI.Components;
using Punkartuchera.UI.Services;

namespace Punkartuchera.UI.Tests;

public class BackupNoticeTests : UiTestContext
{
    private const string Prefs = "./_content/Punkartuchera.UI/js/punkPrefs.js";
    private const string ShareJs = "./_content/Punkartuchera.UI/js/punkShare.js";

    private static string Ago(int days) => DateTimeOffset.UtcNow.AddDays(-days).ToString("O");

    private BunitJSModuleInterop Setup(bool betaSeen = true, string? last = null, string? since = null, string? snoozedUntil = null)
    {
        SetRendererInfo(new RendererInfo("WebAssembly", isInteractive: true));
        var prefs = JSInterop.SetupModule(Prefs);
        prefs.Setup<bool>("hasFlag", "beta-vista").SetResult(betaSeen);
        prefs.Setup<string?>("getValue", BackupReminder.LastFlag).SetResult(last);
        prefs.Setup<string?>("getValue", BackupReminder.SinceFlag).SetResult(since);
        prefs.Setup<string?>("getValue", BackupReminder.SnoozeFlag).SetResult(snoozedUntil);
        return prefs;
    }

    [Fact]
    public void Shows_a_week_after_the_last_backup_or_the_first_day_with_bands()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.False(BackupReminder.ShowNotice(false, true, now.AddDays(-6), null, now));
        Assert.True(BackupReminder.ShowNotice(false, true, now.AddDays(-7), null, now));
        Assert.Equal(now.AddDays(-2), BackupReminder.CountFrom(now.AddDays(-2), now.AddDays(-30)));
        Assert.Equal(now.AddDays(-30), BackupReminder.CountFrom(null, now.AddDays(-30)));
    }

    [Fact]
    public void Never_shows_without_own_bands_on_the_first_visit_or_while_snoozed()
    {
        var now = DateTimeOffset.UtcNow;
        var old = now.AddDays(-20);
        Assert.False(BackupReminder.ShowNotice(false, false, old, null, now));
        Assert.False(BackupReminder.ShowNotice(true, true, old, null, now));
        Assert.False(BackupReminder.ShowNotice(false, true, old, now.AddDays(1), now));
        Assert.True(BackupReminder.ShowNotice(false, true, old, now.AddDays(-1), now));
        Assert.False(BackupReminder.ShowNotice(false, true, null, null, now));
    }

    [Fact]
    public async Task Says_how_many_days_since_the_last_backup()
    {
        await CreateBandAsync("Los Oxidados", Get<Punkartuchera.Core.Rules.Rulebook>().Lists[0].Id);
        Setup(last: Ago(9));

        var notice = Render<BackupNotice>();

        notice.WaitForAssertion(() => Assert.Contains("Hace 9 días", notice.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Starts_counting_the_first_day_it_sees_a_band()
    {
        await CreateBandAsync("Los Oxidados", Get<Punkartuchera.Core.Rules.Rulebook>().Lists[0].Id);
        Setup();

        var notice = Render<BackupNotice>();

        notice.WaitForAssertion(() => Assert.Contains(JSInterop.Invocations, i => i.Identifier == "setValue" && Equals(i.Arguments[0], BackupReminder.SinceFlag)));
        Assert.Empty(notice.FindAll("aside"));
    }

    [Fact]
    public void Stays_hidden_without_bands()
    {
        Setup(since: Ago(30));

        var notice = Render<BackupNotice>();

        Assert.Empty(notice.FindAll("aside"));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "setValue");
    }

    [Fact]
    public async Task Making_the_backup_hides_it_and_restarts_the_count()
    {
        await CreateBandAsync("Los Oxidados", Get<Punkartuchera.Core.Rules.Rulebook>().Lists[0].Id);
        Setup(since: Ago(8));
        JSInterop.SetupModule(ShareJs).Setup<string>("shareFile", _ => true).SetResult("shared");

        var notice = Render<BackupNotice>();
        notice.WaitForAssertion(() => notice.Find("aside"));
        notice.Find("button.btn--primary").Click();

        notice.WaitForAssertion(() => Assert.Empty(notice.FindAll("aside")));
        Assert.Contains(JSInterop.Invocations, i => i.Identifier == "setValue" && Equals(i.Arguments[0], BackupReminder.LastFlag));
    }

    [Fact]
    public async Task Cancelling_the_share_keeps_it()
    {
        await CreateBandAsync("Los Oxidados", Get<Punkartuchera.Core.Rules.Rulebook>().Lists[0].Id);
        Setup(since: Ago(8));
        JSInterop.SetupModule(ShareJs).Setup<string>("shareFile", _ => true).SetResult("cancelled");

        var notice = Render<BackupNotice>();
        notice.WaitForAssertion(() => notice.Find("aside"));
        notice.Find("button.btn--primary").Click();

        Assert.NotEmpty(notice.FindAll("aside"));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier == "setValue" && Equals(i.Arguments[0], BackupReminder.LastFlag));
    }

    [Fact]
    public async Task Not_now_hides_it_for_a_week()
    {
        await CreateBandAsync("Los Oxidados", Get<Punkartuchera.Core.Rules.Rulebook>().Lists[0].Id);
        Setup(since: Ago(8));

        var notice = Render<BackupNotice>();
        notice.WaitForAssertion(() => notice.Find("aside"));
        notice.Find("button.btn--ghost").Click();

        Assert.Empty(notice.FindAll("aside"));
        var snooze = JSInterop.Invocations.Single(i => i.Identifier == "setValue" && Equals(i.Arguments[0], BackupReminder.SnoozeFlag));
        var until = DateTimeOffset.Parse((string)snooze.Arguments[1]!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(until - DateTimeOffset.UtcNow, TimeSpan.FromDays(6.9), TimeSpan.FromDays(7));
    }
}
