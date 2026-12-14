using Punkartuchera.Core.Missions;
using Punkartuchera.UI.Components.Match;

namespace Punkartuchera.UI.Tests;

public class DiceRollerTests : UiTestContext
{
    [Fact]
    public void The_button_says_luck_and_without_mission_only_shows_the_dice()
    {
        var roller = Render<DiceRoller>();

        Assert.Contains("Suerte", roller.Find(".dice-fab").TextContent, StringComparison.Ordinal);
        roller.Find(".dice-fab").Click();

        Assert.Empty(roller.FindAll(".luck-sections"));
        Assert.NotEmpty(roller.FindAll(".dice-tray"));
    }

    [Fact]
    public void A_mission_table_highlights_the_row_rolled()
    {
        var roller = Render<DiceRoller>(p => p.Add(r => r.Mission, MissionCatalog.Find("la-cabana-del-tio-pum")));
        roller.Find(".dice-fab").Click();

        var sections = roller.FindAll(".luck-section");
        Assert.Equal(["Dados", "Tablas de la misión"], sections.Select(s => s.TextContent.Trim()));
        sections[1].Click();
        Assert.Empty(roller.FindAll(".luck-table__rows li.is-hit"));

        roller.Find(".luck-roll").Click();

        var hit = Assert.Single(roller.FindAll(".luck-table__rows li.is-hit"));
        var face = int.Parse(roller.Find(".luck-result strong").TextContent, System.Globalization.CultureInfo.InvariantCulture);
        var table = MissionLuck.TablesOf(MissionCatalog.Find("la-cabana-del-tio-pum"))[0];
        Assert.Equal(table.RowFor(face).Label, hit.QuerySelector(".luck-table__label")!.TextContent);
    }

    [Fact]
    public void The_compass_points_the_arrow_rolled_or_explains_nine_and_ten()
    {
        var roller = Render<DiceRoller>(p => p.Add(r => r.Mission, MissionCatalog.Find("semillas-espaciales")));
        roller.Find(".dice-fab").Click();

        var sections = roller.FindAll(".luck-section");
        Assert.Equal(["Dados", "Direcciones"], sections.Select(s => s.TextContent.Trim()));
        sections[1].Click();
        Assert.Equal(8, roller.FindAll(".luck-compass__arrow").Count);

        for (var i = 0; i < 30; i++)
        {
            roller.Find(".luck-compass").Click();
            var face = int.Parse(roller.Find(".luck-result strong").TextContent, System.Globalization.CultureInfo.InvariantCulture);
            var hits = roller.FindAll(".luck-compass__arrow.is-hit");
            if (face <= 8)
            {
                Assert.Equal(face.ToString(System.Globalization.CultureInfo.InvariantCulture), Assert.Single(hits).TextContent.Trim());
            }
            else
            {
                Assert.Empty(hits);
                Assert.Contains("vuelve a tirar", roller.Find(".luck-result").TextContent, StringComparison.Ordinal);
            }
        }
    }
}
