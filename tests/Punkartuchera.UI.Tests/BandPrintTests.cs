using System.Globalization;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Services;
using Punkartuchera.UI.Pages.Bands;

namespace Punkartuchera.UI.Tests;

public class BandPrintTests : UiTestContext
{
    [Fact]
    public async Task Shows_the_band_even_if_the_emblem_cannot_be_loaded()
    {
        var band = await CreateBandAsync("Los Oxidados", "chatarreros-1");

        var page = Render<BandPrint>(p => p.Add(d => d.Id, band.Id));

        page.WaitForAssertion(() => Assert.Equal("Los Oxidados", page.Find("h1.print-cover__name").TextContent), TimeSpan.FromSeconds(15));
        Assert.DoesNotContain("Cargando banda", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Band_purchases_are_listed_and_add_up_to_the_total()
    {
        var band = await CreateBandAsync("Los Oxidados", "chatarreros-1");
        Assert.True(BandExtras.Add(band, Get<BandExtras>().Find(BandExtras.Cat, band.FactionId)!));
        await Get<BandService>().SaveAsync(band);

        var page = Render<BandPrint>(p => p.Add(d => d.Id, band.Id));

        page.WaitForAssertion(() => Assert.NotNull(page.Find(".print-extras")), TimeSpan.FromSeconds(15));
        Assert.Contains(BandExtras.Cat, page.Find(".print-extras").TextContent, StringComparison.Ordinal);
        var rows = page.FindAll(".print-roster tbody tr");
        Assert.Equal(band.Members.Count + 1, rows.Count);
        var costs = rows.Select(r => int.Parse(r.QuerySelectorAll("td.num")[^1].TextContent, CultureInfo.InvariantCulture)).Sum();
        Assert.Equal(band.Cost, costs);
        Assert.Equal(band.Cost?.ToString(CultureInfo.InvariantCulture), page.Find(".print-roster tfoot td.num:last-child").TextContent);
    }

    [Fact]
    public async Task Bullets_without_a_firearm_are_marked_and_empty_ones_faded()
    {
        var band = await CreateBandAsync("Los Oxidados", "chatarreros-1");
        var weapons = Get<MemberWeapons>();
        var costs = Get<UnitCostCalculator>();
        var unarmed = band.Members.First(m => !weapons.CanBuyAmmo(m, band.FactionId, costs.FindTroop(m.Role, band.FactionId) is not null));
        unarmed.Ammo = 2;
        foreach (var other in band.Members.Where(m => m != unarmed))
        {
            other.Ammo = 0;
        }

        await Get<BandService>().SaveAsync(band);

        var page = Render<BandPrint>(p => p.Add(d => d.Id, band.Id));

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".print-bullet--surplus")), TimeSpan.FromSeconds(15));
        Assert.Equal(band.Members.Count - 1, page.FindAll(".print-bullet--empty").Count);
        Assert.Contains("Le sobran las balas", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Broken_limits_are_warned_on_screen_but_not_printed()
    {
        var band = await CreateBandAsync("Los Oxidados", "chatarreros-1");
        var weapons = Get<MemberWeapons>();
        var costs = Get<UnitCostCalculator>();
        band.Members.First(m => !weapons.CanBuyAmmo(m, band.FactionId, costs.FindTroop(m.Role, band.FactionId) is not null)).Ammo = 2;
        await Get<BandService>().SaveAsync(band);

        var page = Render<BandPrint>(p => p.Add(d => d.Id, band.Id));

        page.WaitForAssertion(() => Assert.NotNull(page.Find(".print-toolbar #band-limits")), TimeSpan.FromSeconds(15));
        Assert.Empty(page.FindAll(".print-doc #band-limits"));
    }

    [Fact]
    public async Task Situational_modifiers_are_a_list_with_the_resulting_value()
    {
        var band = await CreateBandAsync("Los Oxidados", "chatarreros-1");

        var page = Render<BandPrint>(p => p.Add(d => d.Id, band.Id));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".print-situ li")), TimeSpan.FromSeconds(15));
        Assert.Matches(@"\([A-Za-z]+ \d+\)", page.Find(".print-situ li").TextContent);
    }
}
