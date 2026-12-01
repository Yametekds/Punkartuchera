using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Punkartuchera.UI.Components;
using Punkartuchera.UI.Services;

namespace Punkartuchera.UI.Tests;

public class MovingNoticeTests : UiTestContext
{
    private static readonly Uri NewSite = new("https://punkartuchera.com/");

    [Theory]
    [InlineData("https://yametekds.github.io/Punkartuchera/", SiteMoveSide.Old)]
    [InlineData("https://punkartuchera.com/", SiteMoveSide.New)]
    [InlineData("https://PUNKARTUCHERA.com/reglas", SiteMoveSide.New)]
    [InlineData("http://localhost:5000/", SiteMoveSide.None)]
    [InlineData("https://otra-web.github.io/Punkartuchera/", SiteMoveSide.None)]
    public void Knows_which_side_of_the_move_it_is_on(string current, SiteMoveSide expected) =>
        Assert.Equal(expected, SiteMove.Where(new Uri(current), NewSite));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("punkartuchera.com")]
    [InlineData("http://punkartuchera.com/")]
    [InlineData("javascript:alert(1)")]
    public void Without_a_valid_https_address_there_is_no_move(string? configured)
    {
        Assert.Null(SiteMove.PublicUrl(configured));
        Assert.Equal(SiteMoveSide.None, SiteMove.Where(SiteMove.PreviousUrl, SiteMove.PublicUrl(configured)));
    }

    [Fact]
    public void On_the_new_site_it_offers_to_restore_when_nothing_is_saved()
    {
        Configure("https://localhost/");

        var notice = Render<MovingNotice>();

        notice.WaitForAssertion(() => Assert.Contains("¿Vienes de la dirección antigua?", notice.Markup, StringComparison.Ordinal));
        Assert.Contains("https://yametekds.github.io/Punkartuchera/usuario", notice.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_the_new_site_it_stays_quiet_once_there_are_bands()
    {
        Configure("https://localhost/");
        await CreateBandAsync("Los Míos", "pandilleros-1");

        var notice = Render<MovingNotice>();

        notice.WaitForAssertion(() => Assert.Empty(notice.FindAll("aside")));
    }

    [Fact]
    public void Without_a_configured_address_it_shows_nothing()
    {
        Configure("");

        var notice = Render<MovingNotice>();

        Assert.Empty(notice.FindAll("aside"));
    }

    private void Configure(string publicUrl) =>
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Site:PublicUrl"] = publicUrl })
            .Build());
}
