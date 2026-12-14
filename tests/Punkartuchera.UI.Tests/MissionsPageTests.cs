using Punkartuchera.Core.Missions;
using Punkartuchera.UI.Pages.Misiones;

namespace Punkartuchera.UI.Tests;

public class MissionsPageTests : UiTestContext
{
    [Fact]
    public void Without_query_shows_every_mission()
    {
        var page = Render<MissionsPage>();

        Assert.Equal(MissionCatalog.All.Count, page.FindAll(".mission-grid .mission-card").Count);
    }

    [Fact]
    public void Typing_filters_the_list_and_keeps_the_numbers()
    {
        var page = Render<MissionsPage>();

        page.Find("#mission-query").Input("CUBATA");

        var card = Assert.Single(page.FindAll(".mission-grid .mission-card"));
        Assert.Equal("mision-sujetame-el-cubata", card.Id);
        var number = MissionCatalog.All.Select((m, i) => (m.Id, i + 1)).Single(x => x.Id == "sujetame-el-cubata").Item2;
        Assert.Contains(number.ToString(System.Globalization.CultureInfo.InvariantCulture), page.Find(".mission-grid .mission-card__number").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_hits_shows_the_notice()
    {
        var page = Render<MissionsPage>();

        page.Find("#mission-query").Input("zzzz");

        Assert.Empty(page.FindAll(".mission-grid"));
        Assert.Contains("Ni rastro de esa misión", page.Find(".rules-search__empty").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Community_card_shows_its_author_and_no_map_when_it_has_none()
    {
        var page = Render<MissionsPage>();

        var ghosts = page.Find("#mision-cazafantasmones");
        Assert.Contains("Escenario de delKampo", ghosts.TextContent, StringComparison.Ordinal);
        Assert.Contains("Punkomunidad 2025", ghosts.TextContent, StringComparison.Ordinal);
        Assert.Empty(ghosts.QuerySelectorAll(".mission-card__map"));
        Assert.NotEmpty(page.Find("#mision-barrio-sesico").QuerySelectorAll(".mission-card__map"));
        Assert.Contains("Sin zonas contaminadas", page.Find("#mision-la-fosa").TextContent, StringComparison.Ordinal);
        Assert.Equal("Minicampaña El día de todos tus muertos · 3 de 3", page.Find("#mision-la-rave-de-todos-tus-muertos .mission-card__campaign").TextContent);
    }

    [Fact]
    public void Random_starts_with_the_official_ones_and_follows_the_selector()
    {
        var page = Render<MissionsPage>();
        var options = page.FindAll(".mission-pool__option");
        Assert.Equal(["Oficiales", "Comunidad", "Todas"], options.Select(o => o.TextContent.Trim()));
        Assert.Equal("true", options[0].GetAttribute("aria-pressed"));

        for (var i = 0; i < 20; i++)
        {
            page.Find(".page-header .btn--blood").Click();
            Assert.Empty(page.FindAll(".mission-lucky .mission-card__author"));
        }

        page.FindAll(".mission-pool__option")[1].Click();
        Assert.Equal("true", page.FindAll(".mission-pool__option")[1].GetAttribute("aria-pressed"));
        for (var i = 0; i < 20; i++)
        {
            page.Find(".page-header .btn--blood").Click();
            Assert.NotEmpty(page.FindAll(".mission-lucky .mission-card__author"));
        }
    }

    [Fact]
    public void Cards_show_the_version_the_pot_objective_and_the_creatures()
    {
        var page = Render<MissionsPage>();

        Assert.NotEmpty(page.Find("#mision-cazafantasmones").QuerySelectorAll(".mission-card__version"));
        Assert.Empty(page.Find("#mision-sujetame-el-cubata").QuerySelectorAll(".mission-card__version"));
        Assert.Equal("torneo/reglas", page.Find("#mision-el-hacha-de-la-paz .mission-card__pot a").GetAttribute("href"));
        Assert.Empty(page.FindAll("#mision-cazafantasmones .mission-card__pot"));
        Assert.Contains("×6", page.Find("#mision-semillas-espaciales .mission-card__creatures").TextContent, StringComparison.Ordinal);
    }
}
