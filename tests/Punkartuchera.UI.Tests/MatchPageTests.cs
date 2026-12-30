using Punkartuchera.Core.Matches;
using Punkartuchera.Relay.Contracts;
using Punkartuchera.UI.Pages.Partida;

namespace Punkartuchera.UI.Tests;

public class MatchPageTests : UiTestContext
{
    private async Task<IMatchService> StartAsync()
    {
        var own = await CreateBandAsync("Los Míos", "pandilleros-1");
        var rival = await CreateBandAsync("Los Otros", "mutardos-1");
        var matches = Get<IMatchService>();
        await matches.StartLocalAsync(own.Id, rival.Id);
        return matches;
    }

    [Fact]
    public async Task A_closed_online_match_offers_to_resume_it()
    {
        var own = await CreateBandAsync("Los Míos", "pandilleros-1");
        var store = Get<ISavedMatchStore>();
        var closed = new ActiveMatch
        {
            Mode = MatchMode.Guest,
            OwnBandId = own.Id,
            OwnBandName = own.Name,
            RivalBandName = "Los Otros",
            ClosedByRival = true,
            Ticket = new RelayTicket("K7Q2XM", "jugador", "llave", false, DateTimeOffset.UtcNow),
        };
        await store.SaveAsync(closed);
        await store.SetCurrentIdAsync(closed.Id);

        var page = Render<MatchPage>();

        page.WaitForAssertion(() => Assert.Contains("Se acabó", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Reabrir sala", page.Find(".match-closed").TextContent, StringComparison.Ordinal);
        Assert.Contains("Entrar con código nuevo", page.Find(".match-closed").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_bands_it_asks_to_build_one_first()
    {
        var page = Render<MatchPage>();

        page.WaitForAssertion(() => Assert.Contains("Sin banda no hay bronca", page.Markup, StringComparison.Ordinal));
        Assert.Equal("bandas/nueva", page.Find(".punk-empty a").GetAttribute("href"));
    }

    [Fact]
    public async Task The_match_cannot_start_until_the_rival_is_chosen()
    {
        await CreateBandAsync("Los Míos", "pandilleros-1");
        var page = Render<MatchPage>();

        page.WaitForAssertion(() => page.Find("button.btn--primary"));
        var start = page.FindAll("button.btn--primary").Single(b => b.TextContent.Contains("A pelear", StringComparison.Ordinal));
        Assert.True(start.HasAttribute("disabled"));
    }

    [Fact]
    public async Task A_local_match_shows_both_bands_with_everyone_pending()
    {
        var matches = await StartAsync();
        var page = Render<MatchPage>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("section.match-side").Count));
        var own = matches.Current!.Own;
        var count = page.Find("#match-side-own .match-side__count").TextContent;
        Assert.Contains($"{own.Count} en pie de {own.Count}", count, StringComparison.Ordinal);
        Assert.Contains($"{own.Count} por actuar", count, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Marking_a_member_as_done_updates_the_match_and_the_pending_count()
    {
        var matches = await StartAsync();
        var page = Render<MatchPage>();
        page.WaitForAssertion(() => page.Find("#match-side-own .match-toggle--pending"));

        page.Find("#match-side-own .match-toggle--pending").Click();

        page.WaitForAssertion(() => Assert.True(matches.Current!.Own[0].Activated));
        var own = matches.Current!.Own;
        Assert.Contains($"{own.Count - 1} por actuar", page.Find("#match-side-own .match-side__count").TextContent, StringComparison.Ordinal);
        Assert.Equal("true", page.FindAll("#match-side-own .match-toggle")[0].GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task A_downed_member_no_longer_counts_as_standing()
    {
        var matches = await StartAsync();
        var page = Render<MatchPage>();
        page.WaitForAssertion(() => page.Find("#match-side-own .match-toggle--down"));

        page.Find("#match-side-own .match-toggle--down").Click();

        page.WaitForAssertion(() => Assert.True(matches.Current!.Own[0].Down));
        var own = matches.Current!.Own;
        Assert.Contains($"{own.Count - 1} en pie de {own.Count}", page.Find("#match-side-own .match-side__count").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_creatures_there_is_no_creatures_tab()
    {
        await StartAsync();
        var page = Render<MatchPage>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("section.match-side").Count));
        Assert.Empty(page.FindAll(".match-tabs--creatures"));
        Assert.Empty(page.FindAll("#match-creatures"));
    }

    [Fact]
    public async Task A_mission_with_creatures_adds_their_tab_and_counts_wounds()
    {
        var matches = await StartAsync();
        await matches.SetMissionAsync("semillas-espaciales");
        var page = Render<MatchPage>();

        page.WaitForAssertion(() => page.Find(".match-tabs--creatures"));
        var tabs = page.FindAll(".match-tabs--creatures [role=tab]");
        Assert.Equal(3, tabs.Count);
        Assert.Contains("Bichos", tabs[2].TextContent, StringComparison.Ordinal);

        tabs[2].Click();
        Assert.Equal("creatures", page.Find(".match-sides").GetAttribute("data-tab"));
        Assert.Equal(2, page.FindAll("#match-creatures .creature-card").Count);
        Assert.Equal(7, page.FindAll("#match-creatures .stepper").Count);

        page.Find("#match-creatures .stepper button").Click();
        page.WaitForAssertion(() => Assert.Equal(1, matches.Current!.CreatureWounds.Values.Sum()));
    }

    [Fact]
    public async Task A_mission_with_rules_is_checked_against_the_chosen_band()
    {
        var band = await CreateBandAsync("Los Míos", "pandilleros-1");
        Get<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("partida?mision=mata-mutila-quema");
        var page = Render<MatchPage>();

        page.WaitForAssertion(() => page.Find(".mission-condition"));
        var notice = page.Find(".mission-condition").TextContent;
        Assert.Contains("400 puntos", notice, StringComparison.Ordinal);
        Assert.Contains($"Tu banda vale {band.Cost} puntos", notice, StringComparison.Ordinal);
        Assert.Equal("tutoriales/misiones-con-normas", page.Find(".mission-condition__help").GetAttribute("href"));
    }

    [Fact]
    public async Task A_mission_without_rules_shows_no_notice()
    {
        await CreateBandAsync("Los Míos", "pandilleros-1");
        Get<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("partida?mision=semillas-espaciales");
        var page = Render<MatchPage>();

        page.WaitForAssertion(() => page.Find("button.btn--primary"));
        Assert.Empty(page.FindAll(".mission-condition"));
    }

    [Fact]
    public async Task An_infiltrated_member_waits_off_the_table_and_appears_with_its_entry()
    {
        var own = await CreateBandAsync("Los Chatarras", "chatarreros-1");
        var rival = await CreateBandAsync("Los Otros", "mutardos-1");
        var matches = Get<IMatchService>();
        await matches.StartLocalAsync(own.Id, rival.Id);
        var sonda = matches.Current!.Own.FindIndex(m => m.Role == "Sonda");
        var page = Render<MatchPage>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll("#match-side-own .match-member__infiltrate")));
        page.Find("#match-side-own .match-member__infiltrate").Click();

        page.WaitForAssertion(() => Assert.True(matches.Current!.Own[sonda].Hidden));
        var count = page.Find("#match-side-own .match-side__count").TextContent;
        Assert.Contains($"{own.Members.Count - 1} por actuar", count, StringComparison.Ordinal);
        Assert.Contains("1 infiltrada", count, StringComparison.Ordinal);

        await matches.SetRoundAsync(2);
        page.WaitForAssertion(() => page.Find("#match-side-own .match-infiltration"));
        Assert.Empty(page.FindAll("#match-side-own .match-member__infiltrate"));

        page.Find("#match-side-own .match-toggle--appear").Click();

        page.WaitForAssertion(() => Assert.False(matches.Current!.Own[sonda].Hidden));
        var reveal = page.Find(".reveal");
        var name = matches.Current!.Own[sonda].Name;
        Assert.Equal(name, page.Find(".reveal__name").TextContent);
        Assert.Contains(name, page.Find(".reveal__line").TextContent, StringComparison.Ordinal);

        reveal.Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".reveal")));
    }

    [Fact]
    public async Task Leaving_round_four_warns_about_members_still_infiltrated()
    {
        var own = await CreateBandAsync("Los Chatarras", "chatarreros-1");
        var rival = await CreateBandAsync("Los Otros", "mutardos-1");
        var matches = Get<IMatchService>();
        await matches.StartLocalAsync(own.Id, rival.Id);
        var sonda = matches.Current!.Own.FindIndex(m => m.Role == "Sonda");
        await matches.SetMemberAsync(MatchSide.Own, sonda, hidden: true);
        await matches.SetRoundAsync(4);
        foreach (var side in new[] { MatchSide.Own, MatchSide.Rival })
        {
            for (var i = 0; i < matches.Current!.MembersOf(side).Count; i++)
            {
                await matches.SetMemberAsync(side, i, activated: true);
            }
        }

        var page = Render<MatchPage>();
        page.WaitForAssertion(() => page.Find(".match-bar__next"));
        page.Find(".match-bar__next").Click();

        page.WaitForAssertion(() => Assert.Contains("última oportunidad", page.Find(".match-bar__confirm").TextContent, StringComparison.Ordinal));
        Assert.Equal(4, matches.Current!.Round);
    }
}
