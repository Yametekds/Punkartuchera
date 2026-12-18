using Punkartuchera.Core.Missions;

namespace Punkartuchera.Core.Tests;

public class MissionLuckTests
{
    private static readonly int[] Dice = [6, 8, 10];

    [Fact]
    public void Every_id_points_to_a_mission_of_the_catalog()
    {
        Assert.All(MissionLuck.KnownIds, id => Assert.NotNull(MissionCatalog.Find(id)));
    }

    [Fact]
    public void Every_table_covers_each_face_of_its_die_exactly_once()
    {
        var tables = MissionCatalog.All.SelectMany(MissionLuck.TablesOf).ToList();

        Assert.NotEmpty(tables);
        Assert.All(tables, table =>
        {
            Assert.Contains(table.Die, Dice);
            var faces = table.Rows.SelectMany(r => r.Faces).Order().ToList();
            Assert.Equal(Enumerable.Range(1, table.Die), faces);
            Assert.All(table.Rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Text)));
        });
    }

    [Fact]
    public void Rows_are_found_by_the_face_rolled()
    {
        var trap = Assert.Single(MissionLuck.TablesOf(MissionCatalog.Find("la-cabana-del-tio-pum")));

        Assert.Equal("1-3", trap.RowFor(2).Label);
        Assert.Equal("10", trap.RowFor(10).Label);
        Assert.Equal("Impar", MissionLuck.TablesOf(MissionCatalog.Find("la-taberna-de-nepe"))[1].RowFor(7).Label);
    }

    [Fact]
    public void Missions_without_random_stuff_get_nothing()
    {
        Assert.Empty(MissionLuck.TablesOf(MissionCatalog.Find("agente-toxico")));
        Assert.Null(MissionLuck.DirectionOf(MissionCatalog.Find("agente-toxico")));
        Assert.Empty(MissionLuck.TablesOf(null));
        Assert.Null(MissionLuck.DirectionOf(null));
        Assert.NotNull(MissionLuck.DirectionOf(MissionCatalog.Find("semillas-espaciales")));
    }

    [Fact]
    public void Rolls_stay_inside_the_die()
    {
        var random = new Random(7);
        for (var i = 0; i < 200; i++)
        {
            Assert.InRange(MissionLuck.Roll(8, random), 1, 8);
        }
    }

    [Fact]
    public void Official_missions_with_moving_objectives_bring_the_compass_and_their_tables()
    {
        string[] moving = ["abrazame-y-boom", "gestion-de-estres", "no-hay-huevos", "sondas-del-espacio-exterior", "vampirizame", "vaya-caos"];
        Assert.All(moving, id => Assert.NotNull(MissionLuck.DirectionOf(MissionCatalog.Find(id))));

        string[] withTables = ["cementerio-de-olvifantes", "flipabobos", "mundo-vegano", "sueltalo", "vaya-caos"];
        Assert.All(withTables, id => Assert.NotEmpty(MissionLuck.TablesOf(MissionCatalog.Find(id))));
        Assert.Equal("7-10", MissionLuck.TablesOf(MissionCatalog.Find("sueltalo"))[0].RowFor(8).Label);
    }
}
