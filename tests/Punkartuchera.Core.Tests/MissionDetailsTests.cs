using Punkartuchera.Core.Missions;

namespace Punkartuchera.Core.Tests;

public class MissionDetailsTests
{
    [Fact]
    public void Every_id_points_to_a_mission_of_the_catalog()
    {
        Assert.All(MissionDetails.KnownIds, id => Assert.NotNull(MissionCatalog.Find(id)));
    }

    [Fact]
    public void Every_community_mission_has_its_version_and_the_official_ones_none()
    {
        Assert.All(MissionCatalog.All, m =>
        {
            if (m.IsCommunity)
            {
                Assert.Matches(@"^\d+\.\d+$", MissionDetails.VersionOf(m));
            }
            else
            {
                Assert.Null(MissionDetails.VersionOf(m));
            }
        });
    }

    [Fact]
    public void Creatures_have_a_profile_and_unique_ids_inside_each_mission()
    {
        var withCreatures = MissionCatalog.All.Where(m => MissionDetails.CreaturesOf(m).Count > 0).ToList();

        Assert.NotEmpty(withCreatures);
        Assert.All(withCreatures, m =>
        {
            var creatures = MissionDetails.CreaturesOf(m);
            Assert.Equal(creatures.Count, creatures.Select(c => c.Id).Distinct().Count());
            Assert.All(creatures, c =>
            {
                Assert.InRange(c.Count, 1, 10);
                Assert.NotEmpty(c.Stats);
                Assert.False(string.IsNullOrWhiteSpace(c.Rules));
                Assert.True(c.Toughness is null or > 0);
            });
        });
    }

    [Fact]
    public void Seeds_of_space_bring_the_chuchulo_and_six_seeds()
    {
        var creatures = MissionDetails.CreaturesOf(MissionCatalog.Find("semillas-espaciales"));

        Assert.Equal(["chuchulo", "semilla"], creatures.Select(c => c.Id));
        Assert.Equal(6, creatures[1].Count);
        Assert.Equal("semillas-espaciales/semilla/2", creatures[1].WoundKey("semillas-espaciales", 2));
        Assert.Empty(MissionDetails.CreaturesOf(null));
        Assert.Empty(MissionDetails.CreaturesOf(MissionCatalog.All[0]));
    }

    [Fact]
    public void Only_the_three_pot_scenarios_score_the_tournament_objective()
    {
        Assert.Equal(
            ["el-hacha-de-la-paz", "la-sombra-de-la-raptura", "majauchsuwi-awakens"],
            MissionCatalog.All.Where(MissionDetails.ScoresPotObjective).Select(m => m.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Pest_control_brings_the_biter()
    {
        var biter = Assert.Single(MissionDetails.CreaturesOf(MissionCatalog.Find("control-de-plagas")));

        Assert.Equal("Mordedor", biter.Name);
        Assert.Equal(3, biter.Toughness);
    }
}
