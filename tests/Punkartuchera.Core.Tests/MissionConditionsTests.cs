using Punkartuchera.Core.Missions;

namespace Punkartuchera.Core.Tests;

public class MissionConditionsTests
{
    private static readonly MissionCondition Race = MissionConditions.Of(MissionCatalog.Find("como-alma-que-lleva-el-diablo"))!;

    private static List<MemberRules> Minis(int count) =>
        [.. Enumerable.Range(1, count).Select(i => new MemberRules($"Mini {i}", []))];

    [Fact]
    public void Only_the_two_missions_with_rules_have_conditions()
    {
        Assert.Equal(
            ["como-alma-que-lleva-el-diablo", "mata-mutila-quema"],
            MissionCatalog.All.Where(m => MissionConditions.Of(m) is not null).Select(m => m.Id).Order(StringComparer.Ordinal));
        Assert.Null(MissionConditions.Of(null));
    }

    [Fact]
    public void A_band_over_the_points_or_the_minis_does_not_fit()
    {
        var check = MissionConditions.Check(Race, 420, Minis(13));

        Assert.False(check.Fits);
        Assert.Equal(["Tu banda vale 420 puntos: se pasa 20 de los 400.", "Llevas 13 minis: el máximo son 12."], check.Problems);
    }

    [Fact]
    public void A_band_under_the_points_fits_and_is_told_what_is_left()
    {
        var check = MissionConditions.Check(Race, 385, Minis(12));

        Assert.True(check.Fits);
        Assert.Equal(["Tu banda vale 385 puntos: te quedan 15 por gastar."], check.Notes);
        Assert.True(MissionConditions.Check(Race, 400, Minis(5)) is { Fits: true, Notes.Count: 0 });
    }

    [Fact]
    public void Lost_rules_are_listed_by_mini()
    {
        List<MemberRules> members =
        [
            new("Rata", ["Raudo", "Escoria"]),
            new("Pepa", ["Todoterreno"]),
            new("Lolo", ["raudo"]),
            new("Lolo", ["Raudo"]),
        ];

        var check = MissionConditions.Check(Race, 400, members);

        Assert.True(check.Fits);
        Assert.Equal(["Rata, Lolo ×2 pierden Raudo.", "Pepa pierde Todoterreno."], check.Notes);
    }

    [Fact]
    public void Unknown_cost_only_reminds_the_limit()
    {
        var check = MissionConditions.Check(MissionConditions.Of(MissionCatalog.Find("mata-mutila-quema"))!, null, Minis(20));

        Assert.True(check.Fits);
        Assert.Contains("400", Assert.Single(check.Notes), StringComparison.Ordinal);
    }
}
