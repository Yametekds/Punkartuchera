using Microsoft.AspNetCore.Components;
using Punkartuchera.UI.Components;
using Punkartuchera.UI.Pages.Bands;

namespace Punkartuchera.UI.Tests;

public class HomeTests : UiTestContext
{
    [Fact]
    public void Without_bands_the_home_explains_the_app_and_links_its_sections()
    {
        var page = Render<BandList>();

        page.WaitForAssertion(() => Assert.NotNull(page.Find("nav[aria-label='Qué puedes hacer']")));
        foreach (var href in new[] { "bandas/nueva", "reglas", "misiones", "mapa", "partida", "tutoriales" })
        {
            Assert.NotNull(page.Find($"nav[aria-label='Qué puedes hacer'] a[href='{href}']"));
        }
    }

    [Fact]
    public void Without_bands_the_home_links_the_official_game_site()
    {
        var page = Render<BandList>();

        page.WaitForAssertion(() =>
        {
            var link = page.Find("a[href='https://punkapocalyptic.com/']");
            Assert.Equal("Punkapocalyptic", link.TextContent);
            Assert.Equal("noopener", link.GetAttribute("rel"));
        });
    }

    [Fact]
    public async Task With_bands_the_explanation_is_gone()
    {
        await CreateBandAsync("Los Míos", "pandilleros-1");

        var page = Render<BandList>();

        page.WaitForAssertion(() => Assert.Contains("Los Míos", page.Markup, StringComparison.Ordinal));
        Assert.Empty(page.FindAll("nav[aria-label='Qué puedes hacer']"));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("bandas", true)]
    public void Only_the_home_is_indexable(string path, bool noIndex)
    {
        Get<NavigationManager>().NavigateTo(path);

        var page = Render<BandList>();

        var description = page.FindComponent<PageDescription>();
        Assert.Equal(noIndex, description.Instance.NoIndex);
    }

    [Theory]
    [InlineData("", "Punkartuchera · Gestor de bandas de Punkapocalyptic. Tus bandas")]
    [InlineData("bandas", "Tus bandas")]
    public void Only_the_home_heading_names_the_app(string path, string heading)
    {
        Get<NavigationManager>().NavigateTo(path);

        var page = Render<BandList>();

        Assert.Equal(heading, Assert.Single(page.FindAll("h1")).TextContent.Trim());
        Assert.Equal("Tus bandas", page.Find("h1").ChildNodes.Last().TextContent.Trim());
    }

    [Fact]
    public void Short_descriptions_stay_as_they_are()
    {
        Assert.Equal("Reglas de Punkapocalyptic.", PageDescription.Shorten("Reglas de Punkapocalyptic."));
    }

    [Fact]
    public void Long_descriptions_are_cut_at_a_whole_word()
    {
        var text = string.Join(' ', Enumerable.Repeat("chatarra", 40));

        var shortened = PageDescription.Shorten(text);

        Assert.True(shortened.Length <= PageDescription.MaxLength);
        Assert.EndsWith("chatarra…", shortened, StringComparison.Ordinal);
    }
}
