using Punkartuchera.Core.Missions;

namespace Punkartuchera.Core.Tests;

public class MissionCatalogTests
{
    [Fact]
    public void Has_the_eighteen_scenarios_of_the_pdf_in_order_and_then_the_loose_ones()
    {
        var book = MissionCatalog.All.Where(m => m.Source is null).ToList();
        Assert.Equal(18, book.Count);
        Assert.Equal(book.OrderBy(m => m.Page).Select(m => m.Id), book.Select(m => m.Id));
        Assert.Equal(book, MissionCatalog.All.Take(book.Count));
        Assert.Equal(MissionCatalog.All.Count, MissionCatalog.All.Select(m => m.Id).Distinct().Count());
        Assert.All(book, m =>
        {
            Assert.InRange(m.Page, 5, 23);
            Assert.InRange(m.ContaminatedZones!.Value, 1, 2);
        });
        Assert.All(MissionCatalog.All, m =>
        {
            Assert.InRange(m.Page, 1, 65);
            Assert.False(string.IsNullOrWhiteSpace(m.Summary));
            Assert.False(string.IsNullOrWhiteSpace(m.Scoring));
            Assert.Matches("^[a-z0-9-]+$", m.Id);
        });
    }

    [Fact]
    public void Adds_the_three_punkachopo_scenarios_with_the_zones_left_to_the_organizers()
    {
        var chopo = MissionCatalog.All.Where(m => m.Source == MissionCatalog.Punkachopo2026).ToList();

        Assert.Equal(["los-ultimos-frutos-del-baden", "parasitos", "menudo-monton-de-mierda"], chopo.Select(m => m.Id));
        Assert.Equal([8, 9, 10], chopo.Select(m => m.Page));
        Assert.All(chopo, m =>
        {
            Assert.Null(m.ContaminatedZones);
            Assert.True(m.HasArt);
        });
        Assert.Equal(2026, MissionCatalog.Punkachopo2026.Year);
    }

    [Fact]
    public void Missions_outside_the_scenarios_pdf_carry_their_source_and_year()
    {
        var punkalabazas = MissionCatalog.Find("punkalabazas")!;

        Assert.Same(MissionCatalog.Punkalabazas, punkalabazas.Source);
        Assert.Equal(2026, punkalabazas.Source!.Year);
        Assert.Null(MissionCatalog.Find("agua-pura")!.Source);
    }

    [Fact]
    public void Finds_by_id_and_ignores_unknown_ones()
    {
        Assert.Equal("Agua pura", MissionCatalog.Find("agua-pura")!.Name);
        Assert.Null(MissionCatalog.Find("no-existe"));
        Assert.Null(MissionCatalog.Find(null));
    }

    [Fact]
    public void Random_never_repeats_the_current_one()
    {
        var random = new Random(7);
        for (var i = 0; i < 200; i++)
        {
            Assert.NotEqual("rat-pack", MissionCatalog.Random(random, "rat-pack").Id);
        }

        Assert.Contains(MissionCatalog.Random(random), MissionCatalog.All);
    }

    [Fact]
    public void Pdf_link_opens_the_page_of_the_mission()
    {
        Assert.EndsWith("Escenarios_.pdf#page=17", MissionCatalog.PdfLink(MissionCatalog.Find("sondas-del-espacio-exterior")!));
        Assert.EndsWith("Punkalabazas.pdf#page=1", MissionCatalog.PdfLink(MissionCatalog.Find("punkalabazas")!));
        Assert.Equal("Punkalabazas 2026", MissionCatalog.DocumentName(MissionCatalog.Find("punkalabazas")!));
    }

    [Fact]
    public void Document_and_pages_are_cited_for_every_mission()
    {
        var sondas = MissionCatalog.Find("sondas-del-espacio-exterior")!;

        Assert.Equal("Escenarios", MissionCatalog.DocumentName(sondas));
        Assert.Equal("pp. 17-18", MissionCatalog.PageLabel(sondas));
        Assert.Equal("p. 5", MissionCatalog.PageLabel(MissionCatalog.Find("abrazame-y-boom")!));
    }

    [Fact]
    public void A_source_not_published_on_the_web_has_no_link_and_is_cited_by_name_and_year()
    {
        var parasitos = MissionCatalog.Find("parasitos")!;

        Assert.Null(MissionCatalog.PdfLink(parasitos));
        Assert.Equal("Punkachopo 2026", MissionCatalog.DocumentName(parasitos));
    }

    [Fact]
    public void Every_mission_has_its_photo_and_map_from_the_pdf()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Punkartuchera.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var folder = Path.Combine(dir!.FullName, "src", "Punkartuchera.UI", "wwwroot", "img", "misiones");
        Assert.All(MissionCatalog.All.Where(m => m.HasArt), m =>
        {
            Assert.True(File.Exists(Path.Combine(folder, $"{m.Id}.webp")), m.Id);
            Assert.Equal(m.ShowsMap, File.Exists(Path.Combine(folder, $"{m.Id}-mapa.webp")));
        });
        Assert.All(MissionCatalog.All, m =>
        {
            for (var n = 1; n <= m.Pages; n++)
            {
                var page = n > 1 ? $"{m.Id}-{n}.webp" : $"{m.Id}.webp";
                Assert.True(File.Exists(Path.Combine(folder, "paginas", page)), page);
            }
        });
        Assert.All(MissionCatalog.All.Select(m => m.Source).OfType<MissionSource>().Distinct(), s =>
            Assert.True(File.Exists(Path.Combine(folder, $"pegatina-{s.Id}.webp")), s.Id));
    }

    [Fact]
    public void Community_scenarios_go_last_with_their_page_author_and_source()
    {
        var community = MissionCatalog.All.Where(m => m.IsCommunity).ToList();

        Assert.NotEmpty(community);
        Assert.Equal(community, MissionCatalog.All.TakeLast(community.Count));
        Assert.Equal(community.OrderBy(m => m.Page).Select(m => m.Id), community.Select(m => m.Id));
        Assert.All(community, m =>
        {
            Assert.Same(MissionCatalog.Punkomunidad, m.Source);
            Assert.InRange(m.Page, 6, 65);
            Assert.False(string.IsNullOrWhiteSpace(m.Author), m.Id);
            Assert.True(m.HasArt);
        });
        Assert.All(MissionCatalog.All.Where(m => !m.IsCommunity), m => Assert.Null(m.Author));

        var furgon = MissionCatalog.Find("asalto-al-furgon-del-colacao")!;
        Assert.Equal(9, furgon.Page);
        Assert.Equal("Alex Rata, Flautaman, Álvaro Unami y Miguelo", furgon.Author);
        Assert.True(furgon.ShowsMap);
        Assert.False(MissionCatalog.Find("cazafantasmones")!.ShowsMap);
        Assert.Equal(4, MissionCatalog.Find("barritas-energeticas")!.ContaminatedZones);
        Assert.Equal(0, MissionCatalog.Find("el-libro-de-las-pesadillas")!.ContaminatedZones);
        Assert.Equal(32, MissionCatalog.Find("huelete-las-manos")!.Page);
        Assert.True(MissionCatalog.Find("la-cabana-del-tio-pum")!.ShowsMap);
        Assert.Equal(56, MissionCatalog.Find("ya-tocaba-bano")!.Page);
        Assert.Equal(52, community.Count);
    }

    [Fact]
    public void Punkomunidad_is_a_community_source_without_web_pdf()
    {
        var marrano = MissionCatalog.Find("a-la-caza-del-marrano-mecanico")!;

        Assert.True(MissionCatalog.Punkomunidad.Community);
        Assert.False(MissionCatalog.Punkachopo2026.Community);
        Assert.Null(MissionCatalog.PdfLink(marrano));
        Assert.Equal("Punkomunidad 2025", MissionCatalog.DocumentName(marrano));
    }

    [Theory]
    [InlineData(MissionPool.Official, false)]
    [InlineData(MissionPool.Community, true)]
    public void Random_only_draws_from_the_chosen_pool(MissionPool pool, bool community)
    {
        var random = new Random(3);
        for (var i = 0; i < 300; i++)
        {
            Assert.Equal(community, MissionCatalog.Random(random, pool: pool).IsCommunity);
        }
    }

    [Fact]
    public void Random_from_every_mission_reaches_both_kinds()
    {
        var random = new Random(5);
        var drawn = Enumerable.Range(0, 400).Select(_ => MissionCatalog.Random(random, pool: MissionPool.All)).ToList();

        Assert.Contains(drawn, m => m.IsCommunity);
        Assert.Contains(drawn, m => !m.IsCommunity);
    }

    [Fact]
    public void Minicampaign_scenarios_say_their_campaign_and_step()
    {
        var summer = MissionCatalog.All.Where(m => m.Campaign == MissionCatalog.SummerCampaign).ToList();
        var dead = MissionCatalog.All.Where(m => m.Campaign == MissionCatalog.DeadCampaign).ToList();

        Assert.Equal(["birra-helada", "el-camion-de-los-polos-de-uranio", "guirismog-y-la-piscina-radiactiva"], summer.Select(m => m.Id));
        Assert.Equal([1, 2, 3], dead.Select(m => m.CampaignStep!.Value));
        Assert.Equal("Minicampaña veraniega del Páramo · 2 de 3", MissionCatalog.CampaignLabel(summer[1]));
        Assert.Null(MissionCatalog.CampaignLabel(MissionCatalog.Find("la-fosa")!));
        Assert.All(MissionCatalog.All.Where(m => m.Campaign is not null && m.Source != MissionCatalog.FreakWars2026), m => Assert.True(m.IsCommunity));
    }

    [Fact]
    public void Adds_the_freak_wars_minicampaign_in_story_order()
    {
        var freak = MissionCatalog.All.Where(m => m.Source == MissionCatalog.FreakWars2026).ToList();

        Assert.Equal(["el-craabnaval", "la-comitiva-funesta", "el-des-entierro-de-la-sardina"], freak.Select(m => m.Id));
        Assert.Equal([2, 3, 1], freak.Select(m => m.Page));
        Assert.Equal([2, 0, 2], freak.Select(m => m.ContaminatedZones!.Value));
        Assert.All(freak, m =>
        {
            Assert.Equal(MissionCatalog.SardineCampaign, m.Campaign);
            Assert.False(m.IsCommunity);
            Assert.True(m.HasArt);
            Assert.False(m.ShowsMap);
            Assert.Null(MissionCatalog.PdfLink(m));
            Assert.Equal("Freak Wars 2026", MissionCatalog.DocumentName(m));
        });
        Assert.Equal("Minicampaña El entierro de la sardina · 3 de 3", MissionCatalog.CampaignLabel(freak[2]));
    }
}
