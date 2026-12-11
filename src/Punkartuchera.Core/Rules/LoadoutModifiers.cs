using System.Globalization;
using System.Text.RegularExpressions;
using Punkartuchera.Core.Models;

namespace Punkartuchera.Core.Rules;

/// <summary>
/// Un cambio a un Atributo por algo que lleva el miembro ("Pura chapa", Armatoste: −1 a Agilidad).
/// Con <see cref="Condition"/> solo vale en esa situación y no cambia el número de la ficha.
/// </summary>
public sealed record StatModifier(string StatKey, int Delta, string Source, bool Included, string? Condition = null)
{
    public bool IsConditional => Condition is not null;
}

/// <summary>Lo que sufre el rival por algo que lleva el miembro ("Mata de pelos": −1 a Combate a quien combata con él).</summary>
public sealed record RivalEffect(string Source, string Text);

/// <summary>
/// Cómo queda un Atributo en la hoja de partida por lo que lleva el miembro.
/// <see cref="Delta"/> es lo que se marca encima del número; <see cref="Pending"/> es lo que aún hay
/// que sumar a la ficha guardada (lo que ya venía restado en el perfil oficial no se resta dos veces).
/// </summary>
public sealed record StatAdjustment(int Delta, int Pending, IReadOnlyList<string> Sources)
{
    /// <summary>Cada cambio fijo, con su pieza.</summary>
    public IReadOnlyList<StatModifier> Fixed { get; init; } = [];

    /// <summary>Lo que solo cuenta en una situación concreta; no entra en <see cref="Delta"/>.</summary>
    public IReadOnlyList<StatModifier> Conditional { get; init; } = [];
}

/// <summary>
/// Saca del equipo, las mutaciones y las mejoras de un miembro los cambios de Atributos que duran
/// toda la partida: Armatoste (−1 a Agilidad, Reglas pág. 23) y las compras cuyo texto es solo un
/// bonificador ("Cachas: +2 a Fuerza"), más la tabla de modificadores del reglamento. Lo que depende de
/// la situación (un arma concreta, "hasta el final del Turno", "contra…") va aparte y no cambia la hoja.
/// </summary>
public sealed partial class LoadoutModifiers(Rulebook book, GearLookup lookup, UnitCostCalculator costs)
{
    private static readonly string[] Ranges = ["corta", "media", "larga"];
    private readonly CloseCombat _closeCombat = new(book, lookup);

    private const string Armatoste = "Armatoste";

    /// <summary>Cada cambio, fijo o condicional, con la pieza que lo da.</summary>
    public IReadOnlyList<StatModifier> Of(Miniature member, string? factionId, string? subfactionId = null)
    {
        var troop = costs.FindTroop(member.Role, factionId, subfactionId);
        var ignoresArmatoste = troop?.Rules.Any(r => IgnoresArmatoste(r.Text)) == true;
        var result = new List<StatModifier>();
        foreach (var (entry, source, fromProfile) in Entries(member, factionId, troop))
        {
            if (entry.Stat is { } stat && entry.Delta != 0)
            {
                result.Add(new StatModifier(stat, entry.Delta, source.Text, fromProfile, source.Condition(entry.When)));
            }
        }

        var included = IncludedNames(member);
        foreach (var name in Owned(member))
        {
            var isIncluded = included.Remove(RulesText.Fold(name));
            var info = lookup.Find(name, factionId);
            if (info is null)
            {
                continue;
            }

            // Armatoste: un solo objeto con esta regla, así que nunca resta más de 1.
            if (info.SpecialRules.Any(r => RulesText.Fold(r) == RulesText.Fold(Armatoste)))
            {
                if (!ignoresArmatoste && !result.Any(m => m.Source.EndsWith($"({Armatoste})", StringComparison.Ordinal)))
                {
                    result.Add(new StatModifier("ag", -1, $"{name.Trim()} ({Armatoste})", isIncluded));
                }

                continue;
            }

            if (info.Kind is GearInfoKind.Extra or GearInfoKind.Gear && !InTable(name))
            {
                foreach (var (stat, delta) in FlatBonuses(info.Summary))
                {
                    result.Add(new StatModifier(stat, delta, name.Trim(), isIncluded));
                }
            }
        }

        result.AddRange(WeaponModifiers(member, factionId));
        return result;
    }

    /// <summary>
    /// Lo que cada arma suma o resta al usarla: el Combate y la Fuerza de las armas cuerpo a cuerpo
    /// (también las de disparo que pelean como maza) y la Fuerza por distancia de las que se lanzan ("F+1/F/F-1").
    /// </summary>
    private IEnumerable<StatModifier> WeaponModifiers(Miniature member, string? factionId)
    {
        var included = IncludedNames(member);
        foreach (var gear in member.Gear)
        {
            var isIncluded = included.Remove(RulesText.Fold(gear.Name));
            var name = UnitCostCalculator.Parse(gear.Name).Name;
            if (FindWeapon(name, factionId) is not { } weapon)
            {
                continue;
            }

            if (weapon.Kind == WeaponKind.Melee)
            {
                foreach (var modifier in Melee(weapon, gear.Name.Trim(), isIncluded, "en cuerpo a cuerpo"))
                {
                    yield return modifier;
                }

                continue;
            }

            var bands = (weapon.Strength ?? string.Empty).Split('/');
            for (var i = 0; i < bands.Length && i < Ranges.Length; i++)
            {
                if (ThrownStrength().Match(bands[i].Trim()) is { Success: true } match && match.Groups[1].Success)
                {
                    var delta = int.Parse(match.Groups[1].Value.Replace("−", "-", StringComparison.Ordinal), CultureInfo.InvariantCulture);
                    if (delta != 0)
                    {
                        yield return new StatModifier("f", delta, gear.Name.Trim(), isIncluded, $"a distancia {Ranges[i]}");
                    }
                }
            }
        }

        foreach (var fallback in _closeCombat.For(member, factionId))
        {
            var source = fallback.From is null ? fallback.Profile.Name : $"{fallback.From} (como {fallback.Profile.Name.ToLowerInvariant()})";
            var when = fallback.From is null ? "en cuerpo a cuerpo, sin armas" : "en cuerpo a cuerpo";
            foreach (var modifier in Melee(fallback.Profile, source, false, when))
            {
                yield return modifier;
            }
        }
    }

    private static IEnumerable<StatModifier> Melee(Weapon weapon, string source, bool included, string when)
    {
        foreach (var (stat, text) in new[] { ("c", weapon.Combat), ("f", weapon.Strength) })
        {
            if (SignedNumber().Match(text?.Trim() ?? string.Empty) is { Success: true } match)
            {
                var delta = int.Parse(match.Value.Replace("−", "-", StringComparison.Ordinal), CultureInfo.InvariantCulture);
                if (delta != 0)
                {
                    yield return new StatModifier(stat, delta, source, included, when);
                }
            }
        }
    }

    private Weapon? FindWeapon(string name, string? factionId)
    {
        var info = lookup.Find(name, factionId);
        if (info?.Kind is not (GearInfoKind.MeleeWeapon or GearInfoKind.RangedWeapon))
        {
            return null;
        }

        var kind = info.Kind == GearInfoKind.MeleeWeapon ? WeaponKind.Melee : WeaponKind.Ranged;
        return book.Weapons
            .Where(w => w.Kind == kind && w.Name == info.Name)
            .OrderBy(w => w.FactionId is null || w.FactionId == factionId ? 0 : 1)
            .FirstOrDefault();
    }

    /// <summary>Lo que el miembro hace sufrir a quien se enfrenta a él, por su equipo, compras y reglas.</summary>
    public IReadOnlyList<RivalEffect> Rival(Miniature member, string? factionId, string? subfactionId = null)
    {
        var troop = costs.FindTroop(member.Role, factionId, subfactionId);
        return Entries(member, factionId, troop)
            .Where(e => e.Entry.Rival is not null)
            .Select(e => new RivalEffect(e.Source.Text, e.Entry.Rival!))
            .Distinct()
            .ToList();
    }

    private sealed record EntrySource(string Text, string? Item)
    {
        public string? Condition(string? when) => when?.Replace("{item}", Item ?? Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Las entradas de la tabla que tocan al miembro: por el nombre de lo que lleva, por las reglas especiales
    /// de sus objetos ("Arco (Difícil de usar)") y por las reglas de su tropa.
    /// </summary>
    private IEnumerable<(ModifierEntry Entry, EntrySource Source, bool Included)> Entries(Miniature member, string? factionId, Troop? troop)
    {
        var owned = Owned(member).ToList();
        var troopRules = troop?.Rules.Select(r => r.Name).ToList() ?? [];
        var all = owned.Concat(troopRules).Select(RulesText.Fold).ToHashSet(StringComparer.Ordinal);
        bool Applies(ModifierEntry entry) => !entry.IgnoredBy.Any(n => all.Contains(RulesText.Fold(n)));

        var included = IncludedNames(member);
        foreach (var name in owned)
        {
            var isIncluded = included.Remove(RulesText.Fold(name));
            foreach (var entry in Table(name).Where(Applies))
            {
                yield return (entry, new EntrySource(name.Trim(), null), isIncluded);
            }

            foreach (var rule in lookup.Find(name, factionId)?.SpecialRules ?? [])
            {
                foreach (var entry in Table(rule).Where(Applies))
                {
                    yield return (entry, new EntrySource($"{name.Trim()} ({rule})", name.Trim()), isIncluded);
                }
            }
        }

        // Las reglas de la tropa vienen con el perfil: cuentan como incluidas.
        foreach (var rule in troopRules)
        {
            foreach (var entry in Table(rule).Where(Applies))
            {
                yield return (entry, new EntrySource(rule, null), true);
            }
        }
    }

    private static IEnumerable<string> Owned(Miniature member) =>
        member.Gear.Select(g => g.Name).Concat(member.Skills).Where(n => !string.IsNullOrWhiteSpace(n));

    private static List<string> IncludedNames(Miniature member) => member.BaseCost is null
        ? Owned(member).Select(RulesText.Fold).ToList()
        : member.Included.Select(RulesText.Fold).ToList();

    private IEnumerable<ModifierEntry> Table(string name)
    {
        var key = RulesText.Fold(name.Trim());
        return book.Modifiers.Where(m => RulesText.Fold(m.Name) == key);
    }

    private bool InTable(string name) => Table(name).Any();

    /// <summary>
    /// Los cambios por Atributo. Lo que trae de serie (o venía en la ficha de control) ya suele estar
    /// en el perfil oficial entre paréntesis: si el valor guardado ya no es el de base, se da por aplicado.
    /// </summary>
    public IReadOnlyDictionary<string, StatAdjustment> For(Miniature member, string? factionId, string? subfactionId = null)
    {
        var all = Of(member, factionId, subfactionId);
        var modifiers = all.Where(m => !m.IsConditional).ToList();
        var result = new Dictionary<string, StatAdjustment>(StringComparer.OrdinalIgnoreCase);
        if (all.Count == 0)
        {
            return result;
        }

        var troop = costs.FindTroop(member.Role, factionId, subfactionId);
        foreach (var group in modifiers.GroupBy(m => m.StatKey))
        {
            var delta = group.Sum(m => m.Delta);
            var included = group.Where(m => m.Included).Sum(m => m.Delta);
            var bought = delta - included;
            var baseValue = troop is not null && troop.Stats.TryGetValue(group.Key, out var text) && FirstNumber().Match(text) is { Success: true } number
                ? int.Parse(number.Groups[1].Value, CultureInfo.InvariantCulture)
                : (int?)null;
            var alreadyApplied = included != 0 && baseValue is { } value && member.GetStat(group.Key, value) != value;
            var pending = bought + (alreadyApplied ? 0 : included);
            if (delta != 0)
            {
                result[group.Key] = new StatAdjustment(delta, pending, group.Select(m => m.Source).ToList()) { Fixed = group.ToList() };
            }
        }

        foreach (var group in all.Where(m => m.IsConditional).GroupBy(m => m.StatKey))
        {
            var current = result.GetValueOrDefault(group.Key) ?? new StatAdjustment(0, 0, []);
            result[group.Key] = current with { Conditional = group.ToList() };
        }

        return result;
    }

    private static bool IgnoresArmatoste(string text)
    {
        var folded = RulesText.Fold(text);
        return folded.Contains("ignora", StringComparison.Ordinal) && folded.Contains("armatoste", StringComparison.Ordinal);
    }

    /// <summary>"+2 a Fuerza." o "+1 Fuerza y Dureza." → cambios. Cualquier texto con más condiciones no cuenta.</summary>
    private IEnumerable<(string Stat, int Delta)> FlatBonuses(string? text)
    {
        if (text is null || FlatBonus().Match(text.Trim()) is not { Success: true } match)
        {
            yield break;
        }

        var delta = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * (match.Groups[1].Value == "+" ? 1 : -1);
        foreach (var name in Regex.Split(match.Groups[3].Value, @"\s*(?:,|\by\b)\s*"))
        {
            var attribute = book.Attributes.FirstOrDefault(a => RulesText.Fold(a.Name) == RulesText.Fold(name.Trim()));
            if (attribute is not null)
            {
                yield return (attribute.Key, delta);
            }
        }
    }

    [GeneratedRegex(@"^([+\-−])(\d+)\s+(?:a\s+(?:la\s+)?)?((?:Acciones|Combate|Precisión|Agilidad|Fuerza|Dureza|Técnica)(?:\s*(?:,|y)\s*(?:Acciones|Combate|Precisión|Agilidad|Fuerza|Dureza|Técnica))*)\.?$")]
    private static partial Regex FlatBonus();

    [GeneratedRegex(@"^[+\-−]\d+$")]
    private static partial Regex SignedNumber();

    [GeneratedRegex(@"^F([+\-−]\d+)?$")]
    private static partial Regex ThrownStrength();

    [GeneratedRegex(@"(\d+)")]
    private static partial Regex FirstNumber();
}
