using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Tournaments;
using Punkartuchera.UI.Pages.Torneo;

namespace Punkartuchera.UI.Tests;

public class TournamentPageTests : UiTestContext
{
    [Fact]
    public async Task Organizer_picks_dirijo_y_juego_and_its_only_band_goes_in_marked()
    {
        var mine = await CreateBandAsync("Los Míos", "pandilleros-1");
        var t = await Get<TournamentService>().OpenAsync("Torneo");
        var page = Render<TournamentPage>(p => p.Add(x => x.Id, t.Id));

        page.WaitForAssertion(() => Assert.Contains("Solo dirijo", page.Markup, StringComparison.Ordinal));
        page.FindAll(".tourney-mode button").Single(b => b.TextContent == "Dirijo y juego").Click();

        page.WaitForAssertion(() => Assert.Contains("Tú · organización", page.Find(".tourney-entries").TextContent, StringComparison.Ordinal));
        Assert.Equal(mine.Id, (await Get<TournamentService>().GetAsync(t.Id))!.HostPlayer!.BandId);

        page.FindAll(".tourney-mode button").Single(b => b.TextContent == "Solo dirijo").Click();

        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".tourney-host")));
        Assert.Null((await Get<TournamentService>().GetAsync(t.Id))!.HostPlayerId);
    }

    [Fact]
    public async Task Organizer_who_plays_sees_their_table_and_marks_the_result_directly_without_code()
    {
        var mine = await CreateBandAsync("Los Míos", "pandilleros-1");
        var rival = await CreateBandAsync("Los Otros", "mutardos-1");
        var service = Get<TournamentService>();
        var t = await service.OpenAsync("Torneo");
        await service.AddPlayerAsync(t.Id, rival.Id, "Rival");
        await service.SetHostBandAsync(t.Id, mine.Id);
        await service.StartAsync(t.Id);
        var page = Render<TournamentPage>(p => p.Add(x => x.Id, t.Id));

        page.WaitForAssertion(() => Assert.Contains("Tu mesa: la 1.", page.Markup, StringComparison.Ordinal));
        page.FindAll("button").Single(b => b.TextContent.Contains("Marcar resultado", StringComparison.Ordinal)).Click();
        page.FindAll("button").Single(b => b.TextContent == "Apuntar resultado").Click();

        page.WaitForAssertion(() => Assert.Equal(MatchOutcome.Draw, service.GetAsync(t.Id).Result!.CurrentRound!.Pairings[0].Result!.Outcome));
        Assert.Equal(ResultSource.Manual, (await service.GetAsync(t.Id))!.CurrentRound!.Pairings[0].Result!.Source);
    }
}
