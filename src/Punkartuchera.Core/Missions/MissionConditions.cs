namespace Punkartuchera.Core.Missions;

/// <summary>Condiciones especiales con las que se monta la banda para una misión.</summary>
/// <param name="Text">Lo que pide el escenario, resumido.</param>
/// <param name="MaxPoints">Puntos de banda, si los fija.</param>
/// <param name="MaxMembers">Máximo de miniaturas, si lo fija.</param>
/// <param name="LostRules">Reglas que las minis pierden en esta misión.</param>
public sealed record MissionCondition(string Text, int? MaxPoints, int? MaxMembers, IReadOnlyList<string> LostRules);

/// <summary>Una miniatura de la banda con los nombres de sus reglas, para comprobar las condiciones.</summary>
public sealed record MemberRules(string Name, IReadOnlyList<string> Rules);

/// <summary>Resultado de comprobar una banda contra las condiciones de su misión.</summary>
/// <param name="Problems">Lo que no cumple.</param>
/// <param name="Notes">Avisos que no impiden jugar (puntos sin gastar, reglas que se pierden).</param>
public sealed record ConditionCheck(IReadOnlyList<string> Problems, IReadOnlyList<string> Notes)
{
    public bool Fits => Problems.Count == 0;
}

/// <summary>Misiones que piden algo especial a la banda y su comprobación.</summary>
public static class MissionConditions
{
    private static readonly Dictionary<string, MissionCondition> ById = new(StringComparer.Ordinal)
    {
        ["mata-mutila-quema"] = new("Se juega obligatoriamente a 400 puntos.", 400, null, []),
        ["como-alma-que-lleva-el-diablo"] = new(
            "Con dos bandas: máximo 12 minis y 400 puntos. Nadie corre con Raudo, Todoterreno ni Protección contra la contaminación: quien la tenga, la pierde.",
            400,
            12,
            ["Raudo", "Todoterreno", "Protección contra la contaminación"]),
    };

    public static MissionCondition? Of(Mission? mission) =>
        mission is not null ? ById.GetValueOrDefault(mission.Id) : null;

    /// <summary>Misiones con condiciones (para comprobar que existen).</summary>
    public static IEnumerable<string> KnownIds => ById.Keys;

    /// <summary>Comprueba una banda: su coste (null si no se sabe) y sus miniaturas con sus reglas.</summary>
    public static ConditionCheck Check(MissionCondition condition, int? cost, IReadOnlyList<MemberRules> members)
    {
        var problems = new List<string>();
        var notes = new List<string>();

        if (condition.MaxPoints is { } max)
        {
            if (cost is null)
            {
                notes.Add($"No sé lo que vale tu banda: comprueba que no pase de {max} puntos.");
            }
            else if (cost > max)
            {
                problems.Add($"Tu banda vale {cost} puntos: se pasa {cost - max} de los {max}.");
            }
            else if (cost < max)
            {
                notes.Add($"Tu banda vale {cost} puntos: te quedan {max - cost} por gastar.");
            }
        }

        if (condition.MaxMembers is { } most && members.Count > most)
        {
            problems.Add($"Llevas {members.Count} minis: el máximo son {most}.");
        }

        foreach (var rule in condition.LostRules)
        {
            // Las minis con el mismo nombre (muchas se llaman como su tipo) se cuentan juntas.
            var who = members.Where(m => m.Rules.Any(r => SameRule(r, rule)))
                .GroupBy(m => m.Name, StringComparer.Ordinal)
                .Select(g => (Name: g.Key, Count: g.Count()))
                .ToList();
            if (who.Count > 0)
            {
                var names = string.Join(", ", who.Select(w => w.Count > 1 ? $"{w.Name} ×{w.Count}" : w.Name));
                notes.Add($"{names} {(who.Sum(w => w.Count) == 1 ? "pierde" : "pierden")} {rule}.");
            }
        }

        return new ConditionCheck(problems, notes);
    }

    private static bool SameRule(string have, string rule) =>
        string.Equals(Rules.RulesText.Fold(Rules.RulesText.StripParameter(have)), Rules.RulesText.Fold(rule), StringComparison.Ordinal);
}
