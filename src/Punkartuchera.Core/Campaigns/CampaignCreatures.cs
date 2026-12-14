using Punkartuchera.Core.Missions;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Campaigns;

/// <summary>Los bichos y NPC de la campaña como fichas de bicho, para la pestaña Bichos de la partida.</summary>
public static class CampaignCreatures
{
    /// <summary>Prefijo de las heridas de los perfiles de campaña en <see cref="Matches.ActiveMatch.CreatureWounds"/>.</summary>
    public const string WoundScope = "campana";

    /// <summary>Ficha del perfil, o null si es un bicho de misión que ya no existe.</summary>
    public static MissionCreature? ToCreature(CampaignProfile profile, IReadOnlyList<StatDefinition> stats)
    {
        var id = profile.Id.ToString("N");
        switch (profile.Kind)
        {
            case CampaignProfileKind.Mission:
                return CampaignService.FindMissionCreature(profile.MissionId, profile.CreatureId) is { } creature
                    ? creature with { Id = id }
                    : null;

            case CampaignProfileKind.Npc when profile.Npc is { } npc:
                // El equipo de un NPC lleva blindajes y demás: va en el texto como «Equipo», no como «Arma».
                var gear = string.Join(", ", npc.Gear.Select(g => g.Name));
                if (npc.Ammo > 0)
                {
                    gear = $"{gear} · {npc.Ammo} {(npc.Ammo == 1 ? "bala" : "balas")}";
                }

                var rules = string.Join(". ", new[] { gear.Length > 0 ? $"Equipo: {gear}" : "", string.Join(", ", npc.Skills), npc.Notes ?? "" }.Where(t => t.Length > 0));
                return new MissionCreature(id, npc.Name, profile.Count, Stats(npc.Stats, stats),
                    null, rules, npc.Stats.TryGetValue("d", out var d) ? d : null);

            case CampaignProfileKind.Creature:
                return new MissionCreature(id, profile.Name, profile.Count, Stats(profile.Stats, stats),
                    profile.Weapon, profile.Rules ?? string.Empty, profile.Stats.TryGetValue("d", out var toughness) ? toughness : null);

            default:
                return null;
        }
    }

    private static List<CreatureStat> Stats(Dictionary<string, int> values, IReadOnlyList<StatDefinition> stats) =>
        stats.Where(s => values.ContainsKey(s.Key))
            .Select(s => new CreatureStat(s.Abbreviation, values[s.Key].ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .ToList();
}
