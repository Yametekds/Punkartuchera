using Punkartuchera.Core.Campaigns;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Tests;

public class NpcGeneratorTests
{
    private static readonly Rulebook Book = RulebookLoader.LoadEmbedded();
    private static readonly RulebookCatalog Rules = new(Book);
    private static readonly UnitCostCalculator Costs = new(Book);
    private static readonly GearLookup Lookup = new(Book);
    private static readonly MemberWeapons Weapons = new(Lookup);
    private static readonly NpcGenerator Generator = new(Book, new RosterBuilder(Book, Rules), new LoadoutAdvisor(Book, Lookup, Costs), Costs, Weapons);

    public static TheoryData<string> FactionIds()
    {
        var data = new TheoryData<string>();
        foreach (var faction in Generator.Factions)
        {
            data.Add(faction.Id);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(FactionIds))]
    public void Npcs_fit_the_points_and_carry_a_weapon(string factionId)
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var npcs = Generator.Generate(factionId, 300, new Random(seed));

            Assert.NotEmpty(npcs);
            Assert.True(npcs.Sum(n => n.Cost ?? 0) <= 300);
            foreach (var npc in npcs)
            {
                if (Weapons.UsesBullets(npc, factionId))
                {
                    Assert.InRange(npc.Ammo, 1, 3);
                }
                else
                {
                    Assert.Equal(0, npc.Ammo);
                }
            }
        }
    }

    [Fact]
    public void Most_npcs_get_a_weapon()
    {
        var npcs = Generator.Factions.SelectMany(f => Generator.Generate(f.Id, 400, new Random(7)).Select(n => (f.Id, n))).ToList();

        var armed = npcs.Count(x => x.n.Gear.Any(g => Lookup.Find(g.Name, x.Id)?.Kind is GearInfoKind.MeleeWeapon or GearInfoKind.RangedWeapon));
        Assert.True(armed >= npcs.Count * 0.9, $"{armed} de {npcs.Count} con arma");
    }

    [Fact]
    public void Repeated_troops_are_numbered_and_tiny_budgets_give_nothing()
    {
        var npcs = Generator.Generate("chatarreros", 600, new Random(3));
        Assert.Equal(npcs.Count, npcs.Select(n => n.Name).Distinct().Count());

        Assert.Empty(Generator.Generate("chatarreros", 1, new Random(3)));
        Assert.Throws<CampaignException>(() => Generator.Generate("inventada", 100, new Random(3)));
    }
}
