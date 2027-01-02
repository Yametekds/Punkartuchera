using Punkartuchera.Core.Missions;
using Punkartuchera.UI.Components.Missions;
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
    public void A_punkachopo_mission_shows_its_sticker_and_cites_the_tournament_without_link()
    {
        var page = Render<MissionPage>(p => p.Add(m => m.Id, "parasitos"));

        page.WaitForAssertion(() => Assert.Equal("Parásitos", page.Find("h1").TextContent));
        var sticker = page.Find(".mission-card__sticker img");
        Assert.Equal("Punkachopo 2026", sticker.GetAttribute("alt"));
        Assert.EndsWith("pegatina-punkachopo-2026.webp", sticker.GetAttribute("src"));
        var meta = page.Find(".mission-card__meta");
        Assert.Contains("las que ponga la organización", meta.TextContent, StringComparison.Ordinal);
        Assert.Contains("Punkachopo 2026, p. 9", page.Find(".mission-document").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_document_button_opens_the_pages_of_the_mission()
    {
        var page = Render<MissionPage>(p => p.Add(m => m.Id, "parasitos"));
        page.WaitForAssertion(() => page.Find(".mission-document").Click());

        Assert.EndsWith("paginas/parasitos.webp", page.Find(".mission-pages__page img").GetAttribute("src"));
        Assert.Empty(page.FindAll(".mission-pages__pdf"));
    }

    [Fact]
    public void A_mission_of_two_pages_shows_both_and_the_official_pdf()
    {
        var page = Render<MissionPage>(p => p.Add(m => m.Id, "sondas-del-espacio-exterior"));
        page.WaitForAssertion(() => page.Find(".mission-document").Click());

        var pages = page.FindAll(".mission-pages__page img").Select(i => i.GetAttribute("src")).ToList();
        Assert.Equal(2, pages.Count);
        Assert.EndsWith("paginas/sondas-del-espacio-exterior-2.webp", pages[1]);
        Assert.EndsWith("Escenarios_.pdf#page=17", page.Find(".mission-pages__pdf").GetAttribute("href"));
    }

    [Fact]
    public void A_mission_of_the_scenarios_pdf_has_no_sticker()
    {
        var page = Render<MissionPage>(p => p.Add(m => m.Id, "agua-pura"));

        page.WaitForAssertion(() => Assert.Equal("Agua pura", page.Find("h1").TextContent));
        Assert.Empty(page.FindAll(".mission-sticker"));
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

    [Fact]
    public void The_picker_shows_the_sticker_on_the_chosen_mission_and_in_the_list()
    {
        var picker = Render<MissionPicker>(p => p.Add(m => m.Value, "menudo-monton-de-mierda"));

        Assert.Equal("Punkachopo 2026", picker.Find(".mission-picker__sticker img").GetAttribute("alt"));
        Assert.Contains("Punkachopo 2026, p. 10", picker.Find(".mission-picker__document").TextContent, StringComparison.Ordinal);

        picker.Find(".mission-picker__actions button").Click();

        var withSticker = MissionCatalog.All.Count(m => m.Source is not null && !m.IsCommunity);
        Assert.Equal(withSticker, picker.FindAll(".mission-option__sticker").Count);
    }
}
