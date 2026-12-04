using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Matches;

/// <summary>Orden de la hoja de partida por Rondas de Agilidad: primero los más rápidos.</summary>
public static class AgilityOrder
{
    public const string StatKey = "ag";

    /// <summary>
    /// Agilidad con los cambios fijos de lo que lleva (Armatoste…). Nulo si no hay ficha o la ficha no
    /// tiene el Atributo.
    /// </summary>
    public static int? Of(Miniature? member, StatAdjustment? adjustment) =>
        member is not null && member.Stats.TryGetValue(StatKey, out var value)
            ? Math.Max(0, value + (adjustment?.Pending ?? 0))
            : null;

    /// <summary>
    /// Posiciones ordenadas de mayor a menor Agilidad. Los empates mantienen el orden de la banda y
    /// los que no tienen Agilidad van al final.
    /// </summary>
    public static IReadOnlyList<int> Sort(IReadOnlyList<int?> agilities) =>
        Enumerable.Range(0, agilities.Count)
            .OrderBy(i => agilities[i] is null)
            .ThenByDescending(i => agilities[i] ?? 0)
            .ToList();
}
