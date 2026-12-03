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
}
