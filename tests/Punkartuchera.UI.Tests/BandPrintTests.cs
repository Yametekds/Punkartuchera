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
}
