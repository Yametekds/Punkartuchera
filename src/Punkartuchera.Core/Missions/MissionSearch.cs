using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Missions;

/// <summary>Filtro del buscador de misiones: por nombre, resumen, puntuación y autor, sin tildes ni mayúsculas.</summary>
public static class MissionSearch
{
    /// <summary>
    /// Misiones que contienen todas las palabras de <paramref name="query"/>, en el orden del catálogo.
    /// Sin palabras devuelve todas.
    /// </summary>
    public static IReadOnlyList<Mission> Filter(IEnumerable<Mission> missions, string? query)
    {
        var words = RulesText.Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return missions.ToList();
        }

        return missions
            .Where(m =>
            {
                var text = RulesText.Fold($"{m.Name} {m.Summary} {m.Scoring} {m.Author}");
                return words.All(w => text.Contains(w, StringComparison.Ordinal));
            })
            .ToList();
    }

    /// <summary>Como <see cref="Filter(IEnumerable{Mission}, string?)"/>, pero solo dentro del grupo elegido.</summary>
    public static IReadOnlyList<Mission> Filter(IEnumerable<Mission> missions, string? query, MissionPool pool) =>
        Filter(missions.Where(m => MissionCatalog.InPool(m, pool)), query);
}
