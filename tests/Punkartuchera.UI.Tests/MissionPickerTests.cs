using Punkartuchera.Core.Missions;
using Punkartuchera.UI.Components.Missions;

namespace Punkartuchera.UI.Tests;

public class MissionPickerTests : UiTestContext
{
    private static IRenderedComponent<MissionPicker> OpenList(IRenderedComponent<MissionPicker> picker)
    {
        picker.Find(".mission-picker__actions button").Click();
        return picker;
    }

    [Fact]
    public void Open_list_has_a_search_box_and_official_missions_only()
    {
        var picker = OpenList(Render<MissionPicker>());

        Assert.Single(picker.FindAll(".mission-picker__search input[type=search]"));
        Assert.Equal(MissionCatalog.All.Count(m => !m.IsCommunity), picker.FindAll(".mission-option").Count);
        Assert.Equal("Misiones", picker.Find(".mission-pool__label").TextContent);
    }

    [Fact]
    public void Pool_buttons_filter_the_list()
    {
        var picker = OpenList(Render<MissionPicker>());

        picker.FindAll(".mission-pool__option")[1].Click();
        Assert.Equal(MissionCatalog.All.Count(m => m.IsCommunity), picker.FindAll(".mission-option").Count);

        picker.FindAll(".mission-pool__option")[2].Click();
        Assert.Equal(MissionCatalog.All.Count, picker.FindAll(".mission-option").Count);
    }

    [Fact]
    public void Typing_filters_within_the_pool()
    {
        var picker = OpenList(Render<MissionPicker>());
        picker.FindAll(".mission-pool__option")[2].Click();

        picker.Find(".mission-picker__search input").Input("CUBATA");

        var option = Assert.Single(picker.FindAll(".mission-option__name"));
        Assert.Equal(MissionCatalog.Find("sujetame-el-cubata")!.Name, option.TextContent);
    }

    [Fact]
    public void Without_hits_shows_the_notice()
    {
        var picker = OpenList(Render<MissionPicker>());

        picker.Find(".mission-picker__search input").Input("zzzz");

        Assert.Empty(picker.FindAll(".mission-option"));
        Assert.Contains("Ni rastro de esa misión", picker.Find(".rules-search__empty").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Choosing_or_closing_clears_the_search()
    {
        var picker = OpenList(Render<MissionPicker>());
        picker.Find(".mission-picker__search input").Input("cubata");
        picker.Find(".mission-option").Click();

        OpenList(picker);
        Assert.Equal("", picker.Find(".mission-picker__search input").GetAttribute("value") ?? "");

        picker.Find(".mission-picker__search input").Input("zzzz");
        picker.Find(".mission-picker__actions button").Click();
        OpenList(picker);
        Assert.Equal("", picker.Find(".mission-picker__search input").GetAttribute("value") ?? "");
    }
}
