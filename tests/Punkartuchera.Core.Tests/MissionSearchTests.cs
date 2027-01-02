using Punkartuchera.Core.Missions;

namespace Punkartuchera.Core.Tests;

public class MissionSearchTests
{
    private static readonly Mission[] Missions =
    [
        new("uno", "Agua pura", 7, "Hay un pozo en el centro.", "Puntos por controlar el pozo.", 1),
        new("dos", "Abrázame y boom", 5, "Bombas por todas partes.", "Puntos por cada Día que resistes.", 1),
        new("tres", "Agente tóxico", 6, "Una nube verde.", "Puntos por sacar bidones.", 2),
    ];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_query_returns_every_mission_in_order(string? query) =>
        Assert.Equal(["uno", "dos", "tres"], MissionSearch.Filter(Missions, query).Select(m => m.Id));

    [Theory]
    [InlineData("agua", "uno")]
    [InlineData("BOMBAS", "dos")]
    [InlineData("bidones", "tres")]
    public void Matches_name_summary_and_scoring(string query, string id) =>
        Assert.Equal([id], MissionSearch.Filter(Missions, query).Select(m => m.Id));

    [Theory]
    [InlineData("abrazame")]
    [InlineData("dia")]
    [InlineData("TÓXICO")]
    public void Ignores_accents_and_case(string query) =>
        Assert.Single(MissionSearch.Filter(Missions, query));

    [Fact]
    public void Every_word_must_appear()
    {
        Assert.Equal(["uno", "tres"], MissionSearch.Filter(Missions, "  ag  puntos ").Select(m => m.Id));
        Assert.Equal(["uno"], MissionSearch.Filter(Missions, "pozo centro").Select(m => m.Id));
        Assert.Empty(MissionSearch.Filter(Missions, "pozo bidones"));
    }

    [Fact]
    public void Finds_real_missions_of_the_catalog() =>
        Assert.Contains(MissionSearch.Filter(MissionCatalog.All, "agua pura"), m => m.Id == "agua-pura");

    [Fact]
    public void Finds_community_scenarios_by_author()
    {
        var found = MissionSearch.Filter(MissionCatalog.All, "delkampo");

        Assert.Contains(found, m => m.Id == "cazafantasmones");
        Assert.All(found, m => Assert.Equal("delKampo", m.Author));
    }

    [Fact]
    public void Filters_by_pool_and_words_together()
    {
        var official = MissionSearch.Filter(MissionCatalog.All, null, MissionPool.Official);
        var community = MissionSearch.Filter(MissionCatalog.All, null, MissionPool.Community);

        Assert.All(official, m => Assert.False(m.IsCommunity));
        Assert.All(community, m => Assert.True(m.IsCommunity));
        Assert.Equal(MissionCatalog.All.Count, official.Count + community.Count);
        Assert.Equal(MissionCatalog.All.Count, MissionSearch.Filter(MissionCatalog.All, null, MissionPool.All).Count);
        Assert.Contains(MissionSearch.Filter(MissionCatalog.All, "delkampo", MissionPool.Community), m => m.Id == "cazafantasmones");
        Assert.Empty(MissionSearch.Filter(MissionCatalog.All, "delkampo", MissionPool.Official));
    }
}
