using Punkartuchera.Core.Players;
using Punkartuchera.UI.Components.Players;
using Punkartuchera.UI.Pages.Jugadores;

namespace Punkartuchera.UI.Tests;

public class PlayersPageTests : UiTestContext
{
    private const string Prefs = "./_content/Punkartuchera.UI/js/punkPrefs.js";

    [Fact]
    public void Stays_closed_until_the_lab_switch_is_on()
    {
        var page = Render<PlayersPage>();

        page.WaitForAssertion(() => Assert.Contains("todavía está en el taller", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("no se queda nada", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Opens_with_the_full_privacy_notice_and_asks_for_the_account()
    {
        EnableLab();
        var page = Render<PlayersPage>();

        page.WaitForAssertion(() => Assert.Contains("Aquí la Punkartuchera no se queda nada", page.Markup, StringComparison.Ordinal));
        Assert.Contains("Todo lo guarda y lo gestiona Punkapocalyptic", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Versión de pruebas", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Entrar con mi cuenta de Punkapocalyptic", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_a_city_lists_nearby_rivals_and_opens_a_chat()
    {
        EnableLab();
        var page = Render<PlayersPage>();
        page.WaitForAssertion(() => page.Find(".players-login button").Click());

        page.Find("#place-query").Input("alcala");
        page.WaitForAssertion(() => page.Find(".players-suggestions__item").Click());
        Assert.Contains("Alcalá de Henares, España", page.Find(".players-place").TextContent, StringComparison.Ordinal);
        Assert.Equal("true", page.Find(".players-switch").GetAttribute("aria-checked"));
        page.Find(".players-profile .btn--primary").Click();

        Assert.NotNull(await Get<IPlayerFinderApi>().GetProfileAsync());
        page.FindAll(".page-tabs__tab")[1].Click();
        page.WaitForAssertion(() => Assert.Contains("La Reina del Óxido", page.Markup, StringComparison.Ordinal));
        Assert.Contains("En tu misma zona", page.Markup, StringComparison.Ordinal);

        page.Find(".players-card .btn--blood").Click();
        page.WaitForAssertion(() => Assert.Contains("Rompe el hielo", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void Lab_switch_turns_the_finder_on_and_off()
    {
        var lab = Render<PlayersLabSection>();
        Assert.Empty(lab.FindAll("a[href='jugadores']"));

        lab.Find(".players-switch").Click();
        Assert.NotEmpty(lab.FindAll("a[href='jugadores']"));
        Assert.Equal([PlayersPage.Flag, "1"], JSInterop.VerifyInvoke("setValue").Arguments);

        lab.Find(".players-switch").Click();
        Assert.Empty(lab.FindAll("a[href='jugadores']"));
    }

    private void EnableLab() =>
        JSInterop.SetupModule(Prefs).Setup<bool>("hasFlag", PlayersPage.Flag).SetResult(true);
}
