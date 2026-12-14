using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Campaigns;

/// <summary>
/// Saca NPC al azar de una facción hasta gastar los puntos que se le den. Cada uno lleva al menos un arma
/// (de cuerpo a cuerpo o a distancia) si su tropa la puede comprar, y si es de fuego, de 1 a 3 balas
/// de regalo que no cuentan en los puntos.
/// </summary>
public sealed class NpcGenerator(Rulebook book, RosterBuilder roster, LoadoutAdvisor advisor, UnitCostCalculator costs, MemberWeapons weapons)
{
    public const int MaxPoints = 2000;

    /// <summary>Tope de NPC por tirada, para que una facción barata no llene la mesa.</summary>
    public const int MaxNpcs = 20;

    /// <summary>Facciones de las que se pueden sacar NPC: las de las bandas, sin los mercenarios sueltos.</summary>
    public IEnumerable<FactionRules> Factions => book.Factions.Where(f => !f.IsMercenaries && f.Troops.Any(t => !t.Personality));

    public IReadOnlyList<Miniature> Generate(string factionId, int points, Random random)
    {
        var faction = book.FindFaction(factionId) ?? throw new CampaignException("Esa facción no existe.");
        var remaining = Math.Clamp(points, 0, MaxPoints);
        var troops = faction.Troops.Where(t => !t.Personality).ToList();
        var generated = new List<Miniature>();

        while (generated.Count < MaxNpcs)
        {
            var affordable = troops.Where(t => t.Cost <= remaining).ToList();
            Miniature? npc = null;
            while (npc is null && affordable.Count > 0)
            {
                var troop = affordable[random.Next(affordable.Count)];
                affordable.Remove(troop);
                npc = Build(troop, faction.Id, remaining, generated, random);
            }

            if (npc is null)
            {
                break;
            }

            remaining -= npc.Cost ?? 0;
            generated.Add(npc);
        }

        Rename(generated);
        return generated;
    }

    /// <summary>Un NPC de esa tropa que quepa en los puntos, o null si no cabe.</summary>
    private Miniature? Build(Troop troop, string factionId, int remaining, List<Miniature> others, Random random)
    {
        var npc = roster.FromTroop(troop, factionId);
        var loadout = advisor.Advise(npc, factionId, null, others);
        if (loadout.Weapons == 0)
        {
            var left = remaining - troop.Cost;
            var options = loadout.Gear
                .Where(o => o.Slot == LoadoutSlot.Weapon && o.CanAdd && !o.Each && o.Cost <= left)
                .ToList();
            if (options.Count > 0)
            {
                var names = npc.Gear.Select(g => g.Name).ToList();
                LoadoutAdvisor.Add(names, options[random.Next(options.Count)]);
                npc.Gear = names.Select(n => new Equipment { Name = n }).ToList();
            }
        }

        costs.Apply(npc, factionId);
        if (npc.Cost > remaining)
        {
            return null;
        }

        // Las balas van de regalo: el coste se queda como estaba.
        if (weapons.UsesBullets(npc, factionId))
        {
            npc.Ammo = random.Next(1, 4);
        }

        return npc;
    }

    /// <summary>Si salen varios de la misma tropa, se numeran: «Marinero 1», «Marinero 2»…</summary>
    private static void Rename(List<Miniature> npcs)
    {
        foreach (var group in npcs.GroupBy(n => n.Name).Where(g => g.Count() > 1))
        {
            var number = 1;
            foreach (var npc in group)
            {
                npc.Name = $"{npc.Name} {number++}";
            }
        }
    }
}
