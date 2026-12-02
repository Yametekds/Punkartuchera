using Punkartuchera.Core.Models;
using Punkartuchera.UI.Components;

namespace Punkartuchera.UI.Tests;

public class MiniPortraitTests : UiTestContext
{
    [Fact]
    public async Task A_photo_that_fails_to_load_shows_the_skull()
    {
        var band = await CreateBandAsync("Los Oxidados", "chatarreros-1");
        var photo = band.Members.Select(m => m.Photo).First(p => p?.Source == PhotoSource.Official);

        var portrait = Render<MiniPortrait>(p => p.Add(c => c.Photo, photo).Add(c => c.Alt, "Sonda"));
        portrait.WaitForAssertion(() => Assert.NotNull(portrait.Find("img")));

        await portrait.Find("img").TriggerEventAsync("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs());

        Assert.Empty(portrait.FindAll("img"));
        Assert.NotNull(portrait.Find(".portrait__empty"));
    }
}
