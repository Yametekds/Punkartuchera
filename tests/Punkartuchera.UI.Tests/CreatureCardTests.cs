using Punkartuchera.Core.Missions;
using Punkartuchera.UI.Components.Missions;

namespace Punkartuchera.UI.Tests;

public class CreatureCardTests : UiTestContext
{
    [Fact]
    public void A_modified_value_goes_small_under_the_base_one()
    {
        var punky = Assert.Single(MissionDetails.CreaturesOf(MissionCatalog.Find("la-punky-de-rojo")));
        var card = Render<CreatureCard>(p => p.Add(c => c.Creature, punky).Add(c => c.MissionId, "la-punky-de-rojo"));

        var agility = card.FindAll(".statbox dd")[0];
        Assert.Equal("(4)", agility.QuerySelector(".creature-card__stat-alt")!.TextContent);
        Assert.StartsWith("5", agility.TextContent, StringComparison.Ordinal);
        Assert.Empty(card.FindAll(".statbox dd")[1].QuerySelectorAll(".creature-card__stat-alt"));
    }
}
