using Punkartuchera.Core.Models;

namespace Punkartuchera.Core.Rules;

public enum LoadoutSlot
{
    Weapon,
    Armor,
    Gear,

    /// <summary>Mutaciones, poderes y demás listas propias: van a las habilidades.</summary>
    Skill,
}

/// <summary>
/// Algo que el reglamento deja comprar a una miniatura, con su precio, su perfil y,
/// si ahora no se puede añadir, el motivo.
/// </summary>
public sealed record LoadoutOption(string Group, string Name, int Cost, LoadoutSlot Slot)
{
    /// <summary>Perfil o texto de reglas en una línea ("Cuerpo a cuerpo · C +0 · F +3…").</summary>
    public string? Summary { get; init; }

    /// <summary>Se compra por unidades (bombas, granadas, arpones): se puede añadir varias veces.</summary>
    public bool Each { get; init; }

    /// <summary>Cuántas lleva ya la miniatura.</summary>
    public int Owned { get; init; }

    /// <summary>Blindaje que lleva ahora y que esta compra sustituye.</summary>
    public string? Replaces { get; init; }

    /// <summary>Por qué no se puede añadir ahora; nulo si se puede.</summary>
    public string? Blocked { get; init; }

    public bool CanAdd => Blocked is null;
}

/// <summary>Cuántas armas puede llevar una tropa ("Al menos una y como máximo dos…").</summary>
public sealed record WeaponLimit(int Min, int Max, string Text);

/// <summary>Lo que puede comprar una miniatura y cómo va de armas.</summary>
public sealed record Loadout(
    IReadOnlyList<LoadoutOption> Gear,
    IReadOnlyList<LoadoutOption> Skills,
    WeaponLimit? Limit,
    int Weapons,
    bool Closed,
    bool FromTroopList,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Dice qué armas, blindajes, equipo y mejoras puede comprar una miniatura según el reglamento:
/// las opciones de su tropa (o todo lo de su facción si es una ficha hecha a mano), con las
/// restricciones de armas (máximo, A dos manos, Mamotreto, escudo), un solo blindaje y los
/// límites que marca el reglamento: hasta 3 bombas o arpones, Escasa, lo que es único por banda,
/// quién puede comprar de cada lista propia (Reliquias, Mutaciones, Artículos de coña…) y cuántas,
/// y el equipo vetado en cada subfacción.
/// </summary>
public sealed class LoadoutAdvisor(Rulebook book, GearLookup lookup, UnitCostCalculator costs)
{
    private const int ScarceLimit = 3;

    /// <summary>Lo que se compra por unidades (bombas, arpones…) llega hasta 3 y cuenta como una sola arma.</summary>
    public const int MaxEach = 3;

    /// <param name="others">El resto de miniaturas de la banda, para los límites por banda.</param>
    public Loadout Advise(Miniature member, string? factionId, string? subfactionId = null, IEnumerable<Miniature>? others = null)
    {
        var troop = costs.FindTroop(member.Role, factionId, subfactionId);
        var closed = troop is not null && !troop.OpenLoadout && (troop.Personality || book.Factions.Any(f => f.IsMercenaries && f.Troops.Contains(troop)));
        var limit = LimitOf(troop);
        var band = (others ?? []).Where(m => m.Id != member.Id).Append(member).ToList();

        var worn = member.Gear.Select(g => Describe(g.Name, factionId)).ToList();
        var weapons = CountWeapons(worn);
        var state = new Worn(
            Weapons: weapons,
            TwoHanded: worn.Any(w => w.TwoHanded),
            Alone: worn.FirstOrDefault(w => w.Alone)?.Name,
            Armor: worn.FirstOrDefault(w => w.Slot == LoadoutSlot.Armor)?.Name,
            Shield: worn.Any(w => IsShield(w.Name)),
            Bulky: worn.FirstOrDefault(w => w.Bulky)?.Name,
            Bomb: worn.Any(w => w.Bomb));
        var restrictions = Restrictions(member, troop, factionId, subfactionId, band);
        var hidden = HiddenBans(troop, factionId, subfactionId);

        var gear = new List<LoadoutOption>();
        var skills = new List<LoadoutOption>();
        // Las Personalidades y los Mercenarios van cerrados, salvo lo que su propia ficha deja comprar (las fieras de Martin Oldman).
        var own = closed ? troop!.EquipmentOptions : [];
        if (!closed || own.Count > 0)
        {
            var seen = new List<string>();
            foreach (var candidate in Candidates(troop, factionId, subfactionId, member)
                .Where(c => !closed || own.Any(o => UnitCostCalculator.SameItem(o.Name, c.Name))))
            {
                if (seen.Any(name => UnitCostCalculator.SameItem(name, candidate.Name)))
                {
                    continue;
                }

                seen.Add(candidate.Name);
                if (hidden.Count > 0 && candidate.Group is null && AlwaysBanned(candidate.Name, hidden, factionId, subfactionId))
                {
                    continue;
                }

                var option = Evaluate(candidate, member, band, limit, state, restrictions, factionId, subfactionId);
                (option.Slot == LoadoutSlot.Skill ? skills : gear).Add(option);
            }
        }

        var optional = restrictions.Any(r => r.Self && (r.Rule.WeaponOptional || r.Rule.Bans.Any(IsWeaponsBan)));
        var warnings = Warnings(optional && limit is not null ? limit with { Min = 0 } : limit, worn);
        if (!closed)
        {
            warnings.AddRange(ExtraWarnings(member, troop, factionId, subfactionId));
            warnings.AddRange(BanWarnings(member, worn, restrictions, factionId, subfactionId));
        }

        if (member.Included.Count > 0)
        {
            var sheet = SheetWarnings(member, troop, limit, closed, factionId, subfactionId, band);
            warnings.RemoveAll(w => sheet.Contains(w) && !w.StartsWith("Le falta", StringComparison.Ordinal) && !w.StartsWith("Tiene que", StringComparison.Ordinal));
        }

        return new Loadout(gear, skills, limit, weapons, closed, troop is not null, warnings);
    }

    /// <summary>
    /// Lo que se pasa de los límites solo con lo que ya venía de serie (las fichas oficiales mandan:
    /// Mutantes con 4 mutaciones, Penitente con granada y botafumeiro). Si se le añade algo más, el aviso cambia y se ve.
    /// </summary>
    private HashSet<string> SheetWarnings(Miniature member, Troop? troop, WeaponLimit? limit, bool closed, string? factionId, string? subfactionId, List<Miniature> band)
    {
        var left = member.Included.Select(RulesText.Fold).ToList();
        bool Take(string name) => left.Remove(RulesText.Fold(name));
        var sheet = new Miniature { Id = member.Id, Role = member.Role };
        sheet.Gear.AddRange(member.Gear.Where(g => Take(g.Name)));
        sheet.Skills.AddRange(member.Skills.Where(Take));

        var worn = sheet.Gear.Select(g => Describe(g.Name, factionId)).ToList();
        var warnings = Warnings(limit, worn);
        if (!closed)
        {
            warnings.AddRange(ExtraWarnings(sheet, troop, factionId, subfactionId));
            warnings.AddRange(BanWarnings(sheet, worn, Restrictions(sheet, troop, factionId, subfactionId, band), factionId, subfactionId));
        }

        return [.. warnings];
    }

    /// <summary>Vetos de la subfacción que no se enseñan ni bloqueados (Colorinchis: nada de armas de fuego).</summary>
    private List<string> HiddenBans(Troop? troop, string? factionId, string? subfactionId) =>
        book.FindFaction(factionId)?.Subfactions.FirstOrDefault(s => s.Id == subfactionId) is { HideBanned: true } subfaction
            ? [.. subfaction.Rules.Where(r => !r.BansOthers && AppliesTo(r, troop)).SelectMany(r => r.Bans)]
            : [];

    /// <summary>Lo vetado, y lo que solo sirve con algo vetado (la bayoneta sin armas de fuego).</summary>
    private bool AlwaysBanned(string name, List<string> bans, string? factionId, string? subfactionId)
    {
        var item = Describe(name, factionId);
        if (bans.Any(ban => Matches(ban, item, item.Slot, factionId, subfactionId)))
        {
            return true;
        }

        return FindGear(name, factionId, subfactionId) is { Requires.Count: > 0 } needs
            && needs.Requires.All(r => bans.Any(ban => RulesText.Fold(ban) == RulesText.Fold(r)));
    }

    /// <summary>Cuántas armas puede llevar la tropa según su ficha; nulo si no elige armas.</summary>
    public static WeaponLimit? LimitOf(Troop? troop) =>
        troop is { WeaponRule: { Length: > 0 } rule, WeaponMax: { } max }
            ? new WeaponLimit(troop.WeaponMin ?? 1, max, rule.Trim())
            : null;

    /// <summary>
    /// Añade una compra a una lista de nombres: lo que va por unidades suma cantidad ("Bomba de humo x2")
    /// y un blindaje nuevo sustituye al que llevaba.
    /// </summary>
    public static void Add(List<string> names, LoadoutOption option)
    {
        if (option.Replaces is not null)
        {
            names.Remove(option.Replaces);
        }

        var index = option.Each ? names.FindIndex(n => UnitCostCalculator.SameItem(UnitCostCalculator.Parse(n).Name, option.Name)) : -1;
        if (index < 0)
        {
            names.Add(option.Name);
            return;
        }

        var quantity = UnitCostCalculator.Parse(names[index]).Quantity + 1;
        names[index] = $"{option.Name} x{quantity}";
    }

    /// <summary>Las listas propias que puede comprar esta tropa, con su límite si lo hay.</summary>
    private IEnumerable<(ExtraGroup Group, ExtraBuyer? Buyer)> ExtrasFor(Troop? troop, FactionRules? faction, FactionRules? subfaction)
    {
        foreach (var owner in new[] { faction, subfaction }.OfType<FactionRules>())
        {
            foreach (var group in owner.Extras)
            {
                if (owner == faction && subfaction is not null && subfaction.BannedExtras.Contains(group.Title))
                {
                    continue;
                }

                if (group.Buyers.Count == 0)
                {
                    yield return (group, null);
                    continue;
                }

                // Ficha hecha a mano: no se sabe qué tropa es, así que no se limita.
                var buyer = troop is null
                    ? null
                    : group.Buyers.FirstOrDefault(b => RulesText.Fold(b.Troop) == RulesText.Fold(troop.Name))
                        ?? group.Buyers.FirstOrDefault(b => b.Troop == "*");
                if (troop is null || buyer is not null)
                {
                    yield return (group, buyer);
                }
            }
        }
    }

    private IEnumerable<Candidate> Candidates(Troop? troop, string? factionId, string? subfactionId, Miniature member)
    {
        var faction = book.FindFaction(factionId);
        var subfaction = faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId);
        var banned = subfaction?.BannedGear
            .Where(b => b.Troops.Count == 0 || (troop is not null && b.Troops.Any(t => SameTroop(t, troop.Name))))
            .SelectMany(b => b.Names)
            .ToList() ?? [];

        foreach (var candidate in Gear().Where(c => !banned.Any(name => UnitCostCalculator.SameItem(name, c.Name))))
        {
            yield return candidate;
        }

        foreach (var (group, buyer) in ExtrasFor(troop, faction, subfaction))
        {
            foreach (var item in group.Items.Where(i => i.Cost is not null))
            {
                if (buyer is not null && buyer.Only.Count > 0 && !buyer.Only.Any(o => UnitCostCalculator.SameItem(o, item.Name)))
                {
                    continue;
                }

                var exempt = group.PerBandExcept.Any(e => UnitCostCalculator.SameItem(e, item.Name));
                var half = group.PerBandHalf.Any(e => UnitCostCalculator.SameItem(e, item.Name));
                yield return new Candidate(item.Name, item.Cost!.Value, false, group, buyer, exempt ? null : group.PerBand * (half ? 2 : 1));
            }
        }

        IEnumerable<Candidate> Gear()
        {
            if (troop is not null)
            {
                foreach (var o in troop.WeaponOptions.Concat(troop.ArmorOptions).Concat(troop.EquipmentOptions).Where(o => o.Cost is not null))
                {
                    yield return new Candidate(o.Name, o.Cost!.Value, o.Each, null, null, PerBandOf(o.Name), o.Scarce, o.Max);
                }

                foreach (var o in troop.EquipmentOptions.Where(o => o.HalfOfCarrier))
                {
                    yield return new Candidate(o.Name, HalfOfMember(o.Name), false, null, null, null);
                }
            }
            else
            {
                // Ficha hecha a mano: todo lo que tiene precio en su facción.
                var pool = faction is null ? book.WeaponsFor(factionId) : book.WeaponsFor(subfaction ?? faction);
                foreach (var w in pool.Where(w => w.Cost is not null).OrderBy(w => w.Kind).ThenBy(w => w.Cost))
                {
                    yield return new Candidate(w.Name, w.Cost!.Value, false, null, null, null);
                }

                foreach (var a in book.Armors.Where(a => a.Cost is not null && Fits(a.FactionId, a.SubfactionId)).OrderBy(a => a.Cost))
                {
                    yield return new Candidate(a.Name, a.Cost!.Value, false, null, null, null);
                }

                foreach (var g in book.Gear.Where(g => g.Cost is not null && !g.Band && g.FactionId is not null && Fits(g.FactionId, g.SubfactionId)))
                {
                    yield return new Candidate(g.Name, g.Cost!.Value, g.Each, null, null, g.PerBand, Max: g.Max);
                }
            }

            foreach (var g in book.Gear.Where(g => g.AnyTroop && g.FactionId is null && g.Cost is not null))
            {
                yield return new Candidate(g.Name, g.Cost!.Value, false, null, null, g.PerBand);
            }

            var noGeneric = troop is not null && new[] { faction, subfaction }.OfType<FactionRules>()
                .Any(f => f.NoGenericGear.Any(t => SameTroop(t, troop.Name)));
            foreach (var owner in new[] { faction, subfaction }.OfType<FactionRules>())
            {
                foreach (var o in owner.GenericGear.Where(o => o.Cost is not null && !noGeneric))
                {
                    if (troop is null || !o.ExcludeTroops.Any(t => SameTroop(t, troop.Name)))
                    {
                        yield return new Candidate(o.Name, o.Cost!.Value, o.Each, null, null, PerBandOf(o.Name));
                    }
                }

                foreach (var g in owner.Gear.Where(g => g.Cost is not null && !g.Band))
                {
                    yield return new Candidate(g.Name, g.Cost!.Value, g.Each, null, null, g.PerBand, Max: g.Max);
                }
            }
        }

        // Lo que costaría con la miniatura tal como va ahora, sin contar lo que ya lleve de esto.
        int HalfOfMember(string name)
        {
            var rest = new Miniature
            {
                Role = member.Role,
                Skills = member.Skills,
                Gear = [.. member.Gear.Where(g => !UnitCostCalculator.SameItem(UnitCostCalculator.Parse(g.Name).Name, name))],
                Ammo = member.Ammo,
                BaseCost = member.BaseCost,
                Included = member.Included,
            };
            return UnitCostCalculator.HalfUp(costs.Calculate(rest, factionId, subfactionId).Total);
        }

        int? PerBandOf(string name) =>
            book.Gear.Concat(faction?.Gear ?? []).Concat(subfaction?.Gear ?? [])
                .FirstOrDefault(g => UnitCostCalculator.SameItem(g.Name, name))?.PerBand;

        bool Fits(string? itemFaction, string? itemSubfaction) =>
            itemFaction is null || (itemFaction == factionId && (itemSubfaction is null || itemSubfaction == subfactionId));
    }

    private LoadoutOption Evaluate(
        Candidate candidate, Miniature member, List<Miniature> band, WeaponLimit? limit, Worn worn,
        IReadOnlyList<Restriction> restrictions, string? factionId, string? subfactionId)
    {
        var item = Describe(candidate.Name, factionId);
        var slot = candidate.Group is not null ? LoadoutSlot.Skill : item.Slot;
        var owned = slot == LoadoutSlot.Skill
            ? member.Skills.Count(s => UnitCostCalculator.SameItem(s, candidate.Name))
            : member.Gear.Where(g => UnitCostCalculator.SameItem(UnitCostCalculator.Parse(g.Name).Name, candidate.Name))
                .Sum(g => UnitCostCalculator.Parse(g.Name).Quantity);

        return new LoadoutOption(candidate.Group?.Title ?? GroupOf(slot, item.Kind), candidate.Name, candidate.Cost, slot)
        {
            Summary = item.Info?.Summary,
            Each = candidate.Each,
            Owned = owned,
            Replaces = slot == LoadoutSlot.Armor && owned == 0 ? worn.Armor : null,
            Blocked = Block(),
        };

        string? Block()
        {
            // Un arma se puede llevar repetida (dos puños balísticos) mientras quepa en su máximo de armas.
            var again = owned > 0 && !candidate.Each && slot == LoadoutSlot.Weapon && !item.Bomb;
            if (owned > 0 && !candidate.Each && !again)
            {
                return slot == LoadoutSlot.Skill ? "Ya la tiene" : "Ya lo lleva";
            }

            if (candidate.Each && owned >= (candidate.Max ?? MaxEach))
            {
                return $"Como máximo {candidate.Max ?? MaxEach}";
            }

            if (owned == 0 && restrictions.FirstOrDefault(r => !UnitCostCalculator.SameItem(r.Rule.Name, candidate.Name)
                    && r.Rule.Bans.Any(ban => Matches(ban, item, slot, factionId, subfactionId))) is { } restriction)
            {
                return restriction switch
                {
                    { Self: false } => $"{restriction.Rule.Name} ({restriction.Owner}): nadie más de la banda puede llevarlo",
                    { Item: true } => $"No se combina con {restriction.Rule.Name}",
                    _ => $"{restriction.Rule.Name}: no puede llevarlo",
                };
            }

            // Lo que no se combina con algo que ya lleva (Garras con armas, un solo tipo de munición…).
            if (owned == 0 && BansOf(candidate.Name, candidate.Group, factionId, subfactionId) is { Count: > 0 } bans
                && Wearing(member, factionId).Where(w => bans.Any(ban => Matches(ban, w.Item, w.Slot, factionId, subfactionId)))
                    .Select(w => w.Item.Name).FirstOrDefault() is { } clash)
            {
                return $"No se combina con {clash}";
            }

            if (owned == 0 && FindGear(candidate.Name, factionId, subfactionId) is { Requires.Count: > 0 } needs
                && !member.Gear.Any(g => needs.Requires.Any(r => StartsWithItem(UnitCostCalculator.Parse(g.Name).Name, r)))
                && !Wearing(member, factionId).Any(w => w.Slot != LoadoutSlot.Skill && needs.Requires.Any(r => Matches(r, w.Item, w.Slot, factionId, subfactionId))))
            {
                return $"Necesita llevar {JoinOr(needs.Requires)}";
            }

            // Miniaturas de la banda (sin contar esta) que ya lo llevan.
            var carriers = band.Count(m => m.Id != member.Id && (slot == LoadoutSlot.Skill
                ? m.Skills.Any(s => UnitCostCalculator.SameItem(s, candidate.Name))
                : m.Gear.Any(g => UnitCostCalculator.SameItem(UnitCostCalculator.Parse(g.Name).Name, candidate.Name))));
            if (owned == 0 && candidate.PerBand is { } perBand && carriers >= perBand)
            {
                return perBand == 1 ? "Única en la banda: ya está en otra miniatura" : $"Como máximo {perBand} en la banda";
            }

            if ((owned == 0 || again) && (item.Scarce || candidate.Scarce)
                && ScarceUnits(band, member, candidate.Name, item.Bomb) + (again ? owned : 0) >= ScarceLimit)
            {
                return $"Escasa: ya hay {ScarceLimit} en la banda";
            }

            if (candidate.Group is { } group && candidate.Buyer is { } buyer)
            {
                var chosen = Chosen(member, group);
                if (chosen.FirstOrDefault(c => c.Includes.Any(i => UnitCostCalculator.SameItem(i, candidate.Name))) is { } includer)
                {
                    return $"Ya va con {includer.Name}";
                }

                if (buyer.Max is { } max && chosen.Count >= max)
                {
                    return max == 1 ? $"Solo puede llevar una de {group.Title}" : $"Ya lleva {max} de {group.Title}";
                }

                if (buyer.MaxPoints is { } maxPoints && chosen.Sum(i => i.Cost ?? 0) + candidate.Cost > maxPoints)
                {
                    return $"Pasaría de {maxPoints} ptos en {group.Title}";
                }
            }

            if ((owned == 0 || again) && item.Bulky && worn.Bulky is not null)
            {
                return $"Ya lleva algo con Armatoste ({worn.Bulky})";
            }

            if (slot == LoadoutSlot.Weapon && (owned == 0 || again))
            {
                if (worn.Alone is not null)
                {
                    return $"Con {worn.Alone} no lleva otra arma";
                }

                if (item.Alone && worn.Weapons > 0)
                {
                    return "No se combina con otras armas";
                }

                // Todas las bombas juntas cuentan como una sola arma.
                if (limit is not null && worn.Weapons >= limit.Max && !(item.Bomb && worn.Bomb))
                {
                    return limit.Max == 1 ? "Ya lleva su arma" : $"Ya lleva {limit.Max} armas";
                }

                if (item.TwoHanded && worn.TwoHanded)
                {
                    return "Ya lleva algo A dos manos";
                }

                if (item.TwoHanded && worn.Shield)
                {
                    return "No se combina con el escudo";
                }
            }

            if (IsShield(candidate.Name) && worn.TwoHanded)
            {
                return "No se combina con armas A dos manos";
            }

            return null;
        }
    }

    /// <summary>Lo que lleva de una lista propia, sin contar lo que ya va dentro de otra (Garras con Garras envenenadas).</summary>
    private static List<NamedText> Chosen(Miniature member, ExtraGroup group)
    {
        var chosen = member.Skills
            .Select(s => group.Items.FirstOrDefault(i => UnitCostCalculator.SameItem(i.Name, s)))
            .OfType<NamedText>()
            .ToList();
        return [.. chosen.Where(c => !chosen.Any(o => o != c && o.Includes.Any(i => UnitCostCalculator.SameItem(i, c.Name))))];
    }

    /// <summary>Lo que falta para cumplir los mínimos de las listas propias (una especialidad, 10 ptos de Rarezas…).</summary>
    private IEnumerable<string> ExtraWarnings(Miniature member, Troop? troop, string? factionId, string? subfactionId)
    {
        if (troop is null)
        {
            yield break;
        }

        var faction = book.FindFaction(factionId);
        var subfaction = faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId);
        foreach (var (group, buyer) in ExtrasFor(troop, faction, subfaction))
        {
            if (buyer is null)
            {
                continue;
            }

            var chosen = Chosen(member, group);
            if (chosen.Count < buyer.Min)
            {
                yield return buyer.Min == 1
                    ? $"Tiene que llevar al menos una de {group.Title}."
                    : $"Tiene que llevar al menos {buyer.Min} de {group.Title}.";
            }

            if (buyer.Max is { } max && chosen.Count > max)
            {
                yield return $"Lleva {chosen.Count} de {group.Title} y su tropa solo permite {max}.";
            }

            var points = chosen.Sum(i => i.Cost ?? 0);
            if (points < buyer.MinPoints)
            {
                yield return $"Tiene que gastar al menos {buyer.MinPoints} ptos en {group.Title} (lleva {points}).";
            }

            if (buyer.MaxPoints is { } maxPoints && points > maxPoints)
            {
                yield return $"Gasta {points} ptos en {group.Title} y el máximo es {maxPoints}.";
            }
        }
    }

    private static bool SameTroop(string a, string b) => RulesText.Fold(a) == RulesText.Fold(b);

    /// <summary>
    /// Las reglas que vetan equipo a esta miniatura: las de su tropa (Escoria), las de su facción o
    /// subfacción que le tocan (Ligeras de ropa), lo que ya lleva y no se combina con otras cosas
    /// (Garras, munición especial) y las de otras miniaturas que vetan al resto de la banda (Imperdonable).
    /// </summary>
    private List<Restriction> Restrictions(Miniature member, Troop? troop, string? factionId, string? subfactionId, List<Miniature> band)
    {
        var faction = book.FindFaction(factionId);
        var subfaction = faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId);
        var list = new List<Restriction>();

        foreach (var rule in troop?.Rules ?? [])
        {
            if (rule.Bans.Count > 0 && !rule.BansOthers)
            {
                list.Add(new Restriction(rule, troop!.Name, Self: true, Item: false));
            }
        }

        foreach (var owner in new[] { faction, subfaction }.OfType<FactionRules>())
        {
            foreach (var rule in owner.Rules.Where(r => r.Bans.Count > 0 && !r.BansOthers && AppliesTo(r, troop)))
            {
                list.Add(new Restriction(rule, owner.Name, Self: true, Item: false));
            }
        }

        foreach (var skill in member.Skills)
        {
            if (FindExtra(skill, faction, subfaction) is { Bans.Count: > 0 } extra)
            {
                list.Add(new Restriction(extra, member.Name, Self: true, Item: true));
            }
        }

        foreach (var gear in member.Gear)
        {
            if (FindGear(UnitCostCalculator.Parse(gear.Name).Name, faction, subfaction) is { Bans.Count: > 0 } item)
            {
                list.Add(new Restriction(new NamedText { Name = item.Name, Text = item.Text, Bans = item.Bans }, member.Name, Self: true, Item: true));
            }
        }

        foreach (var other in band.Where(m => m.Id != member.Id))
        {
            var theirs = costs.FindTroop(other.Role, factionId, subfactionId);
            foreach (var rule in theirs?.Rules.Where(r => r.BansOthers && r.Bans.Count > 0) ?? [])
            {
                list.Add(new Restriction(rule, other.Name, Self: false, Item: false));
            }
        }

        return list;
    }

    private static bool AppliesTo(NamedText rule, Troop? troop) =>
        troop is null
            ? rule.Troops.Count == 0 && rule.ExceptTroops.Count == 0
            : (rule.Troops.Count == 0 || rule.Troops.Any(t => SameTroop(t, troop.Name)))
                && !rule.ExceptTroops.Any(t => SameTroop(t, troop.Name));

    /// <summary>Lo que ya lleva que choca con las reglas que le vetan equipo.</summary>
    private IEnumerable<string> BanWarnings(Miniature member, List<Item> worn, List<Restriction> restrictions, string? factionId, string? subfactionId)
    {
        var bought = worn.Select(w => (w.Name, Item: w, w.Slot))
            .Concat(member.Skills.Select(s => (Name: s, Item: Describe(s, factionId), Slot: LoadoutSlot.Skill)))
            .Where(w => !member.Included.Any(i => UnitCostCalculator.SameItem(i, w.Name)));

        foreach (var (name, item, slot) in bought)
        {
            var hit = restrictions.FirstOrDefault(r => !UnitCostCalculator.SameItem(r.Rule.Name, UnitCostCalculator.Parse(name).Name)
                && r.Rule.Bans.Any(ban => Matches(ban, item, slot, factionId, subfactionId)));
            if (hit is null)
            {
                continue;
            }

            yield return hit switch
            {
                { Self: false } => $"{hit.Rule.Name} ({hit.Owner}): nadie más de la banda puede llevar {name}.",
                { Item: true } => $"{name} no se combina con {hit.Rule.Name}.",
                _ => $"{hit.Rule.Name}: no puede llevar {name}.",
            };
        }
    }

    /// <summary>
    /// Si un veto alcanza a algo: por nombre ("Ballesta" veta "Ballesta pesada"), por regla especial
    /// del objeto ("Arma de fuego"), por clase ("Armas", "Blindaje") o por cómo se llama en la ficha
    /// ("Filo medio incrustado" es un Arma incrustada).
    /// </summary>
    private bool Matches(string ban, Item item, LoadoutSlot slot, string? factionId, string? subfactionId)
    {
        if (IsWeaponsBan(ban))
        {
            return slot == LoadoutSlot.Weapon;
        }

        if (RulesText.Fold(ban) == "blindaje")
        {
            return slot == LoadoutSlot.Armor;
        }

        var name = UnitCostCalculator.Parse(item.Name).Name;
        if (StartsWithItem(name, ban))
        {
            return true;
        }

        var key = RulesText.Fold(RulesText.StripParameter(ban));
        if (slot != LoadoutSlot.Skill && item.Info?.SpecialRules.Any(r => RulesText.Fold(RulesText.StripParameter(r)) == key) == true)
        {
            return true;
        }

        var faction = book.FindFaction(factionId);
        var aliases = FindGear(ban, faction, faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId))?.Aliases ?? [];
        return aliases.Any(a => RulesText.Fold(name).Contains(RulesText.Fold(a), StringComparison.Ordinal));
    }

    private static bool IsWeaponsBan(string ban) => RulesText.Fold(ban) is "armas" or "arma";

    private static bool StartsWithItem(string name, string prefix) =>
        UnitCostCalculator.SameItem(name, prefix)
        || RulesText.Fold(name).StartsWith(RulesText.Fold(prefix) + " ", StringComparison.Ordinal);

    /// <summary>Con qué no se combina algo que se quiere comprar.</summary>
    private List<string> BansOf(string name, ExtraGroup? group, string? factionId, string? subfactionId)
    {
        if (group is not null)
        {
            return group.Items.FirstOrDefault(i => UnitCostCalculator.SameItem(i.Name, name))?.Bans ?? [];
        }

        var faction = book.FindFaction(factionId);
        return FindGear(name, faction, faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId))?.Bans ?? [];
    }

    /// <summary>Todo lo que lleva: equipo y habilidades.</summary>
    private IEnumerable<(Item Item, LoadoutSlot Slot)> Wearing(Miniature member, string? factionId) =>
        member.Gear.Select(g => Describe(g.Name, factionId)).Select(i => (i, i.Slot))
            .Concat(member.Skills.Select(s => (Describe(s, factionId), LoadoutSlot.Skill)));

    private GearItem? FindGear(string name, string? factionId, string? subfactionId)
    {
        var faction = book.FindFaction(factionId);
        return FindGear(name, faction, faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId));
    }

    private GearItem? FindGear(string name, FactionRules? faction, FactionRules? subfaction) =>
        book.Gear.Concat(faction?.Gear ?? []).Concat(subfaction?.Gear ?? [])
            .FirstOrDefault(g => UnitCostCalculator.SameItem(g.Name, name));

    private static NamedText? FindExtra(string name, FactionRules? faction, FactionRules? subfaction) =>
        new[] { faction, subfaction }.OfType<FactionRules>()
            .SelectMany(f => f.Extras).SelectMany(g => g.Items)
            .FirstOrDefault(i => UnitCostCalculator.SameItem(i.Name, name));

    private static string JoinOr(IReadOnlyList<string> names) =>
        (names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} o {names[^1]}").ToLowerInvariant();

    /// <summary>
    /// Unidades de algo Escaso que ya llevan las demás miniaturas: cada arma repetida cuenta,
    /// pero todas las bombas de una misma miniatura cuentan como una.
    /// </summary>
    private static int ScarceUnits(List<Miniature> band, Miniature member, string name, bool bomb) =>
        band.Where(m => m.Id != member.Id)
            .Select(m => m.Gear.Where(g => UnitCostCalculator.SameItem(UnitCostCalculator.Parse(g.Name).Name, name))
                .Sum(g => UnitCostCalculator.Parse(g.Name).Quantity))
            .Sum(units => bomb ? Math.Min(units, 1) : units);

    /// <summary>Armas que cuentan para el máximo: todas las bombas juntas son una sola.</summary>
    private static int CountWeapons(List<Item> worn) =>
        worn.Count(w => w.Slot == LoadoutSlot.Weapon && !w.Bomb) + (worn.Any(w => w.Slot == LoadoutSlot.Weapon && w.Bomb) ? 1 : 0);

    private static List<string> Warnings(WeaponLimit? limit, List<Item> worn)
    {
        var warnings = new List<string>();
        var weapons = CountWeapons(worn);
        if (limit is not null && weapons < limit.Min)
        {
            warnings.Add("Le falta un arma: el reglamento pide al menos una.");
        }

        if (limit is not null && weapons > limit.Max)
        {
            warnings.Add($"Lleva {weapons} armas y su tropa solo permite {limit.Max}.");
        }

        if (worn.Count(w => w.TwoHanded) > 1)
        {
            warnings.Add("Lleva más de un objeto A dos manos.");
        }

        if (worn.FirstOrDefault(w => w.Alone)?.Name is { } alone && weapons > 1)
        {
            warnings.Add($"Con {alone} no puede llevar otras armas.");
        }

        if (worn.Count(w => w.Slot == LoadoutSlot.Armor) > 1)
        {
            warnings.Add("Lleva más de un blindaje.");
        }

        if (worn.Count(w => w.Bulky) > 1)
        {
            warnings.Add("Lleva más de un objeto con Armatoste.");
        }

        return warnings;
    }

    private Item Describe(string name, string? factionId)
    {
        var info = lookup.Find(UnitCostCalculator.Parse(name).Name, factionId);
        var slot = info?.Kind switch
        {
            GearInfoKind.MeleeWeapon or GearInfoKind.RangedWeapon => LoadoutSlot.Weapon,
            GearInfoKind.Armor => LoadoutSlot.Armor,
            _ => LoadoutSlot.Gear,
        };
        var rules = info?.SpecialRules.Select(r => RulesText.Fold(RulesText.StripParameter(r))).ToList() ?? [];
        var alone = info?.Alone == true || rules.Contains("mamotreto");
        return new Item(name, info, slot, info?.Kind,
            TwoHanded: alone && rules.Contains("mamotreto") || rules.Contains("a dos manos"),
            Alone: alone,
            Scarce: rules.Contains("escasa"),
            Bulky: rules.Contains("armatoste"),
            Bomb: rules.Contains("bomba"));
    }

    private static bool IsShield(string name) => RulesText.Fold(UnitCostCalculator.Parse(name).Name) == "escudo";

    private static string GroupOf(LoadoutSlot slot, GearInfoKind? kind) => slot switch
    {
        LoadoutSlot.Weapon => kind == GearInfoKind.RangedWeapon ? "Armas a distancia" : "Armas cuerpo a cuerpo",
        LoadoutSlot.Armor => "Blindaje",
        _ => "Equipo",
    };

    private sealed record Candidate(string Name, int Cost, bool Each, ExtraGroup? Group, ExtraBuyer? Buyer, int? PerBand, bool Scarce = false, int? Max = null);

    private sealed record Item(string Name, GearInfo? Info, LoadoutSlot Slot, GearInfoKind? Kind, bool TwoHanded, bool Alone, bool Scarce, bool Bulky, bool Bomb);

    private sealed record Worn(int Weapons, bool TwoHanded, string? Alone, string? Armor, bool Shield, string? Bulky, bool Bomb);

    /// <param name="Self">El veto es para esta miniatura; si no, viene de otra de la banda.</param>
    /// <param name="Item">Viene de algo que lleva (Garras, munición) y no de una regla.</param>
    private sealed record Restriction(NamedText Rule, string Owner, bool Self, bool Item);
}
