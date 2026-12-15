using Microsoft.AspNetCore.Components;
using Punkartuchera.Core.Campaigns;
using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Missions;
using Punkartuchera.UI.Pages.Bands;
using Punkartuchera.UI.Pages.Campanas;
using Punkartuchera.UI.Pages.Partida;

namespace Punkartuchera.UI.Tests;

public class CampaignEditingTests : UiTestContext
{
    private async Task<Campaign> CampaignAsync(string? minicampaign = null)
    {
        var band = await CreateBandAsync("Los Míos", "pandilleros-1");
        return await Get<CampaignService>().CreateAsync("Verano", band.Id, minicampaign);
    }

    private Task<Campaign?> StoredAsync(Guid id) => Get<CampaignService>().GetAsync(id);

    private void WaitForUri(string end) =>
        Assert.EndsWith(end, Get<NavigationManager>().Uri, StringComparison.Ordinal);

    [Fact]
    public async Task A_handwritten_step_is_added_with_its_title_and_text()
    {
        var campaign = await CampaignAsync();
        var page = Render<CampaignStepEditor>(p => p.Add(x => x.Id, campaign.Id));
        page.WaitForAssertion(() => page.Find("[role=radio]"));

        page.FindAll("[role=radio]").Single(b => b.TextContent.Contains("Escrita a mano", StringComparison.Ordinal)).Click();
        page.Find("input.field__input").Change("La alcantarilla");
        page.Find("textarea").Input("Bajad a por las ratas");
        page.FindAll("button").Single(b => b.TextContent.Contains("Guardar paso", StringComparison.Ordinal)).Click();

        page.WaitForAssertion(() => WaitForUri($"campanas/{campaign.Id}"));
        var step = (await StoredAsync(campaign.Id))!.Steps.Single();
        Assert.Equal(("La alcantarilla", "Bajad a por las ratas", (string?)null), (step.Title, step.Blocks.Single().Text, step.MissionId));
    }

    [Fact]
    public async Task A_step_can_hide_profiles()
    {
        var campaign = await CampaignAsync(MissionCatalog.SummerCampaign);
        campaign.Profiles.Add(new CampaignProfile { Kind = CampaignProfileKind.Creature, Name = "Rata" });
        await Get<CampaignService>().SaveAsync(campaign);
        var step = campaign.Steps[0];

        var page = Render<CampaignStepEditor>(p => p.Add(x => x.Id, campaign.Id).Add(x => x.StepId, step.Id));
        page.WaitForAssertion(() => page.Find("input[type=checkbox]"));
        page.Find("input[type=checkbox]").Change(false);
        page.FindAll("button").Single(b => b.TextContent.Contains("Guardar paso", StringComparison.Ordinal)).Click();

        page.WaitForAssertion(() => WaitForUri($"campanas/{campaign.Id}"));
        var stored = (await StoredAsync(campaign.Id))!;
        Assert.Equal([stored.Profiles[0].Id], stored.Steps[0].HiddenProfiles);
        Assert.Equal(step.MissionId, stored.Steps[0].MissionId);
    }

    [Fact]
    public async Task A_creature_from_scratch_keeps_only_the_stats_filled_in()
    {
        var campaign = await CampaignAsync();
        var page = Render<CampaignCreatureEditor>(p => p.Add(x => x.Id, campaign.Id));
        page.WaitForAssertion(() => page.Find("input.field__input"));

        page.FindAll("input.field__input").First(i => i.GetAttribute("placeholder")?.StartsWith("Rata", StringComparison.Ordinal) == true).Change("Rata gorda");
        page.Find("input[aria-label=Dureza]").Change("4");
        page.Find("input[aria-label=Combate]").Change("3");
        page.FindAll("button").Single(b => b.TextContent.Contains("Guardar bicho", StringComparison.Ordinal)).Click();

        page.WaitForAssertion(() => WaitForUri($"campanas/{campaign.Id}"));
        var profile = (await StoredAsync(campaign.Id))!.Profiles.Single();
        Assert.Equal(("Rata gorda", CampaignProfileKind.Creature), (profile.Name, profile.Kind));
        Assert.Equal(new Dictionary<string, int> { ["c"] = 3, ["d"] = 4 }, profile.Stats);
    }

    [Fact]
    public async Task An_npc_is_recruited_with_the_band_editor()
    {
        var campaign = await CampaignAsync();
        Get<NavigationManager>().NavigateTo($"campanas/{campaign.Id}/npc/nuevo?faccion=craabianos");
        var page = Render<MemberEditor>(p => p.Add(x => x.CampaignId, campaign.Id));
        page.WaitForAssertion(() => Assert.Contains("NPC · Verano", page.Markup, StringComparison.Ordinal));

        page.Find("button.troop-trigger").Click();
        page.WaitForAssertion(() => page.Find(".troop-option"));
        page.FindAll(".troop-option").First(b => b.TextContent.Contains("Marinero", StringComparison.Ordinal)).Click();
        page.FindAll("button").Single(b => b.TextContent.Trim() == "Guardar").Click();

        page.WaitForAssertion(() => WaitForUri($"campanas/{campaign.Id}"));
        var profile = (await StoredAsync(campaign.Id))!.Profiles.Single();
        Assert.Equal((CampaignProfileKind.Npc, "craabianos"), (profile.Kind, profile.FactionId));
        Assert.Contains("Marinero", profile.Npc!.Role, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Random_npcs_are_rolled_and_added()
    {
        var campaign = await CampaignAsync();
        var page = Render<CampaignPage>(p => p.Add(x => x.Id, campaign.Id));
        page.WaitForAssertion(() => page.Find(".campaign-profiles__add"));

        page.FindAll("button").Single(b => b.TextContent.Contains("NPC al azar", StringComparison.Ordinal)).Click();
        page.Find("dialog select").Change("chatarreros");
        page.Find("dialog input[type=number]").Change("200");
        Assert.Equal("3", page.FindAll("dialog input[type=number]")[1].GetAttribute("value"));
        page.FindAll("dialog input[type=number]")[1].Change("2");
        page.FindAll("dialog button").Single(b => b.TextContent.Contains("Tirar", StringComparison.Ordinal)).Click();
        Assert.InRange(page.FindAll(".campaign-roll li").Count, 1, 2);
        page.FindAll("dialog button").Single(b => b.TextContent.Contains("Fichar", StringComparison.Ordinal)).Click();

        var stored = (await StoredAsync(campaign.Id))!;
        Assert.NotEmpty(stored.Profiles);
        Assert.All(stored.Profiles, p => Assert.Equal(("chatarreros", CampaignProfileKind.Npc), (p.FactionId, p.Kind)));
        Assert.True(stored.Profiles.Sum(p => p.Npc!.Cost ?? 0) <= 200);
        page.WaitForAssertion(() => Assert.Equal(stored.Profiles.Count, page.FindAll(".campaign-profile").Count));
    }

    [Fact]
    public async Task Campaign_profiles_show_up_in_the_match_creatures_tab()
    {
        var campaign = await CampaignAsync();
        var rival = await CreateBandAsync("Los Otros", "mutardos-1");
        campaign.Profiles.Add(new CampaignProfile { Kind = CampaignProfileKind.Creature, Name = "Rata gorda", Count = 2, Stats = new() { ["d"] = 3 } });
        campaign.Profiles.Add(new CampaignProfile { Kind = CampaignProfileKind.Creature, Name = "Escondida" });
        campaign.Profiles.Add(new CampaignProfile
        {
            Kind = CampaignProfileKind.Npc, FactionId = "chatarreros",
            Npc = new Miniature { Name = "Sonda", Stats = new() { ["d"] = 3 }, Gear = [new Equipment { Name = "Pistola" }], Ammo = 2 },
        });
        campaign.Steps.Add(new CampaignStep { Title = "Alcantarilla" });
        await Get<CampaignService>().SaveAsync(campaign);
        campaign = (await StoredAsync(campaign.Id))!;
        campaign.Steps[0].HiddenProfiles.Add(campaign.Profiles[1].Id);
        await Get<CampaignService>().SaveAsync(campaign);

        var matches = Get<IMatchService>();
        await matches.StartLocalAsync(campaign.BandId, rival.Id);
        await Get<CampaignService>().JoinCurrentAsync(campaign.Id);

        var page = Render<MatchPage>();
        page.WaitForAssertion(() => Assert.Contains("Bichos y NPC de la campaña", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Rata gorda", page.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Escondida", page.Markup, StringComparison.Ordinal);
        Assert.Equal(3, page.FindAll(".creature-card__copies li").Count);
        var npc = page.Find("#bicho-" + campaign.Profiles[2].Id.ToString("N"));
        Assert.Contains("Pistola", npc.QuerySelector(".gear-item__name")!.TextContent, StringComparison.Ordinal);
        Assert.NotNull(npc.QuerySelector(".gear-item__data:not(.gear-item__data--missing)"));
    }

    [Fact]
    public async Task A_profile_gets_a_photo_straight_from_the_list()
    {
        var campaign = await CampaignAsync();
        campaign.Profiles.Add(new CampaignProfile { Kind = CampaignProfileKind.Npc, FactionId = "chatarreros", Name = "Arponero 2", Npc = new Miniature { Name = "Arponero 2" } });
        await Get<CampaignService>().SaveAsync(campaign);
        var page = Render<CampaignPage>(p => p.Add(x => x.Id, campaign.Id));
        page.WaitForAssertion(() => page.Find(".campaign-profile__photo"));

        page.Find(".campaign-profile__photo").Click();
        page.FindAll("dialog button").Single(b => b.TextContent.Contains("Retratos", StringComparison.Ordinal)).Click();
        page.FindAll("dialog .stock-grid__item")[0].Click();

        var profile = (await StoredAsync(campaign.Id))!.Profiles.Single();
        Assert.NotNull(profile.Photo);
        Assert.Equal(profile.Photo, profile.Npc!.Photo);
    }
}
