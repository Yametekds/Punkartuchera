using Punkartuchera.UI.Pages.Rules;

namespace Punkartuchera.UI.Tests;

public class RulesGearTests : UiTestContext
{
    [Fact]
    public void Shared_weapon_shows_every_faction_that_uses_it()
    {
        var page = Render<RulesGear>();

        var owners = page.FindAll("#trabuco .rules-owner").Select(a => (a.TextContent, a.GetAttribute("href"))).ToList();
        Assert.Equal([("Chatarreros", "reglas/faccion/chatarreros"), ("Craabianos", "reglas/faccion/craabianos")], owners);
        var slasher = Assert.Single(page.FindAll("#motosierra .rules-owner"), a => a.TextContent.Contains("Slashers", StringComparison.Ordinal));
        Assert.Equal("reglas/faccion/idos/subfaccion/slashers", slasher.GetAttribute("href"));
    }

    [Fact]
    public void Weapons_and_armors_link_to_the_official_manual()
    {
        var page = Render<RulesGear>();

        var source = page.Find("#trabuco .source-ref");
        Assert.EndsWith("#page=11", source.GetAttribute("href"), StringComparison.Ordinal);
        Assert.Contains("p. 11", source.TextContent, StringComparison.Ordinal);
        Assert.NotNull(page.Find("#traje-voltaico .source-ref"));
    }

    [Fact]
    public void Faction_filter_includes_borrowed_weapons()
    {
        var page = Render<RulesGear>();

        page.Find("#gear-faction").Change("craabianos");

        Assert.NotNull(page.Find("#trabuco"));
        Assert.Empty(page.FindAll("#vaporeta"));
    }
}
