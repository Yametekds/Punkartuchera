using Punkartuchera.Core.Missions;
using Punkartuchera.UI.Pages.Misiones;

namespace Punkartuchera.UI.Tests;

public class MissionPageTests : UiTestContext
{
    [Fact]
    public void Shows_the_mission_with_its_map_open_and_links_to_the_rest()
    {
        var mission = MissionCatalog.All[0];

        var page = Render<MissionPage>(p => p.Add(m => m.Id, mission.Id));

        page.WaitForAssertion(() => Assert.Equal(mission.Name, page.Find("h1").TextContent));
        Assert.Contains(mission.Summary, page.Markup, StringComparison.Ordinal);
        Assert.Equal(MissionCatalog.All.Count - 1, page.FindAll("nav.rules-jump a").Count);
        if (mission.HasArt)
        {
            Assert.True(page.Find("details.mission-card__map").HasAttribute("open"));
        }
    }

    [Fact]
    public void An_unknown_mission_does_not_break_the_page()
    {
        var page = Render<MissionPage>(p => p.Add(m => m.Id, "no-existe"));

        Assert.Equal("Esa misión no existe", page.Find("h1").TextContent);
    }

    [Fact]
    public void The_list_links_each_mission_to_its_page()
    {
        var page = Render<MissionsPage>();

        page.WaitForAssertion(() => Assert.Equal(MissionCatalog.All.Count, page.FindAll(".mission-card__title a").Count));
        Assert.NotNull(page.Find($"a[href='misiones/{MissionCatalog.All[0].Id}']"));
    }
}
