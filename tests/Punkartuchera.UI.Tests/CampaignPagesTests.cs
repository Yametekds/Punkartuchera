using Microsoft.AspNetCore.Components;
using Punkartuchera.Core.Campaigns;
using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Missions;
using Punkartuchera.UI.Pages.Campanas;
using Punkartuchera.UI.Pages.Partida;

namespace Punkartuchera.UI.Tests;

public class CampaignPagesTests : UiTestContext
{
    [Fact]
    public async Task Creating_a_campaign_opens_it()
    {
        var band = await CreateBandAsync("Los Míos", "pandilleros-1");
        var page = Render<CampaignsHome>();
        page.WaitForAssertion(() => page.Find("input.field__input"));

        page.Find("input.field__input").Input("Verano chungo");
        var kind = page.FindAll(".campaign-kind").Single(b => b.TextContent.Contains(MissionCatalog.SummerCampaign, StringComparison.Ordinal));
        Assert.Contains("Birra helada", kind.TextContent, StringComparison.Ordinal);
        kind.Click();
        Assert.Equal("true", page.FindAll(".campaign-kind").Single(b => b.TextContent.Contains(MissionCatalog.SummerCampaign, StringComparison.Ordinal)).GetAttribute("aria-pressed"));
        page.FindAll("button").Single(b => b.TextContent.Contains("Empezar campaña", StringComparison.Ordinal)).Click();

        var campaign = (await Get<CampaignService>().GetAllAsync()).Single();
        Assert.Equal(("Verano chungo", band.Id, MissionCatalog.SummerCampaign), (campaign.Name, campaign.BandId, campaign.Minicampaign));
        page.WaitForAssertion(() => Assert.EndsWith($"campanas/{campaign.Id}", Get<NavigationManager>().Uri, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_match_started_from_a_campaign_is_saved_into_it()
    {
        var own = await CreateBandAsync("Los Míos", "pandilleros-1");
        await CreateBandAsync("Otra mía", "pandilleros-1");
        await CreateBandAsync("Los Otros", "mutardos-1");
        var campaign = await Get<CampaignService>().CreateAsync("Verano", own.Id, MissionCatalog.SummerCampaign);
        Get<NavigationManager>().NavigateTo($"partida?campana={campaign.Id}");

        var page = Render<MatchPage>();
        page.WaitForAssertion(() => Assert.Contains("Campaña Verano", page.Markup, StringComparison.Ordinal));
        // La banda de la campaña ya está puesta y no se cambia.
        var ownStep = page.Find(".match-step.is-done");
        Assert.Equal("Los Míos", ownStep.QuerySelector(".match-step__done strong")!.TextContent.Trim());
        Assert.Empty(ownStep.QuerySelectorAll("button"));

        page.FindAll("button.faction-tile").Last(b => b.TextContent.Contains("Los Otros", StringComparison.Ordinal)).Click();
        var firstStep = MissionCatalog.All.Single(m => m.Campaign == MissionCatalog.SummerCampaign && m.CampaignStep == 1);
        Assert.Contains(firstStep.Name, page.Find(".mission-picker__name").TextContent, StringComparison.Ordinal);
        page.FindAll("button").Single(b => b.TextContent.Contains("A pelear", StringComparison.Ordinal)).Click();

        var matches = Get<IMatchService>();
        page.WaitForAssertion(() => Assert.Equal(new MatchCampaign(campaign.Id, "Verano", 1), matches.Current?.Campaign));
        Assert.Equal(firstStep.Id, matches.Current!.MissionId);
        Assert.Contains("Partida 1", page.Find(".match-campaign-label").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Terminar y borrar", page.Markup, StringComparison.Ordinal);

        page.FindAll("button").Single(b => b.TextContent.Contains("Guardar en la campaña", StringComparison.Ordinal)).Click();
        page.FindAll("button").Single(b => b.TextContent.Contains("Sí, se acabó", StringComparison.Ordinal)).Click();

        page.WaitForAssertion(() => Assert.EndsWith($"campanas/{campaign.Id}", Get<NavigationManager>().Uri, StringComparison.Ordinal));
        Assert.Null(matches.Current);
        var stored = (await Get<CampaignService>().GetAsync(campaign.Id))!;
        Assert.Equal("Los Otros", stored.Matches.Single().RivalBandName);
    }

    [Fact]
    public async Task The_campaign_page_lists_its_matches_in_order()
    {
        var own = await CreateBandAsync("Los Míos", "pandilleros-1");
        var rival = await CreateBandAsync("Los Otros", "mutardos-1");
        var campaigns = Get<CampaignService>();
        var matches = Get<IMatchService>();
        var campaign = await campaigns.CreateAsync("Verano", own.Id);
        foreach (var (mine, theirs) in new[] { (5, 2), (1, 3) })
        {
            await matches.StartLocalAsync(own.Id, rival.Id);
            await campaigns.JoinCurrentAsync(campaign.Id);
            await matches.SetScoreAsync(MatchSide.Own, mine);
            await matches.SetScoreAsync(MatchSide.Rival, theirs);
            await matches.SetNotesAsync($"Notas {mine}");
            await campaigns.SaveCurrentAsync();
        }

        var page = Render<CampaignPage>(p => p.Add(x => x.Id, campaign.Id));

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".campaign-match").Count));
        Assert.Contains("2 partidas · 1 ganada, 1 perdida", page.Markup, StringComparison.Ordinal);
        var numbers = page.FindAll(".campaign-match__number").Select(n => n.TextContent.Trim());
        Assert.Equal(["2", "1"], numbers);
        Assert.Contains("Perdida", page.FindAll(".campaign-match__result")[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Notas 5", page.Markup, StringComparison.Ordinal);
        Assert.Equal($"partida?campana={campaign.Id}", page.Find("a.btn--primary").GetAttribute("href"));
    }

    [Fact]
    public async Task Downed_minis_roll_serious_injuries_when_the_match_is_saved()
    {
        var own = await CreateBandAsync("Los Míos", "pandilleros-1");
        var rival = await CreateBandAsync("Los Otros", "mutardos-1");
        var campaigns = Get<CampaignService>();
        var matches = Get<IMatchService>();
        var campaign = await campaigns.CreateAsync("Verano", own.Id);
        campaign.SeriousInjuries = true;
        await campaigns.SaveAsync(campaign);
        await matches.StartLocalAsync(own.Id, rival.Id);
        await campaigns.JoinCurrentAsync(campaign.Id);
        await matches.SetMemberAsync(MatchSide.Own, 0, down: true);

        var page = Render<MatchPage>();
        page.WaitForAssertion(() => Assert.Single(page.FindAll("button"), b => b.TextContent.Contains("Guardar en la campaña", StringComparison.Ordinal)));
        page.FindAll("button").Single(b => b.TextContent.Contains("Guardar en la campaña", StringComparison.Ordinal)).Click();
        page.FindAll("button").Single(b => b.TextContent.Contains("Sí, se acabó", StringComparison.Ordinal)).Click();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".injury-roll")));
        page.Find(".injury-roll select").Change("2");
        Assert.Contains("−1 a la Fuerza", page.Find(".injury-roll").TextContent, StringComparison.Ordinal);
        page.FindAll("button").Single(b => b.TextContent.Contains("Apuntar y guardar", StringComparison.Ordinal)).Click();

        page.WaitForAssertion(() => Assert.EndsWith($"campanas/{campaign.Id}", Get<NavigationManager>().Uri, StringComparison.Ordinal));
        var carry = (await campaigns.GetAsync(campaign.Id))!.CarryOf(own.Id, own.Members[0].Id)!;
        Assert.Equal(-1, carry.StatDelta("f"));
    }

    [Fact]
    public async Task What_a_mini_carries_is_changed_between_matches()
    {
        var own = await CreateBandAsync("Los Míos", "pandilleros-1");
        var campaigns = Get<CampaignService>();
        var campaign = await campaigns.CreateAsync("Verano", own.Id, MissionCatalog.SummerCampaign);

        var page = Render<CampaignPage>(p => p.Add(x => x.Id, campaign.Id));
        page.WaitForAssertion(() => Assert.Equal(own.Members.Count, page.FindAll(".carry-row").Count));
        Assert.Contains("Persistencia", page.Find(".campaign-rules").TextContent, StringComparison.Ordinal);
        page.FindAll(".carry-row button")[0].Click();
        page.Find(".carry-editor__add input").Input("Polo de uranio");
        page.Find(".carry-editor__add button").Click();
        page.FindAll("button").Single(b => b.GetAttribute("aria-label") == "Sumar F").Click();
        page.FindAll(".carry-editor button").Single(b => b.TextContent.Trim() == "Guardar").Click();

        page.WaitForAssertion(() => Assert.Contains("Polo de uranio", page.Find(".carry-row").TextContent, StringComparison.Ordinal));
        var carry = (await campaigns.GetAsync(campaign.Id))!.CarryOf(own.Id, own.Members[0].Id)!;
        Assert.Equal((1, "Polo de uranio"), (carry.StatDelta("f"), carry.Items.Single().Name));
    }
}
