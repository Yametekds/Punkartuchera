using System.Globalization;
using System.Text.RegularExpressions;
using Punkartuchera.Core.Models;

namespace Punkartuchera.Core.Rules;

public enum CostLineKind
{
    /// <summary>Coste base de la tropa o el que se puso a mano.</summary>
    Base,

    /// <summary>Ya va incluido en el coste base (equipo fijo, reglas de la tropa).</summary>
    Included,

    /// <summary>Comprado aparte con su precio del reglamento.</summary>
    Purchase,

    /// <summary>No tiene precio en el reglamento: no suma.</summary>
    Unpriced,

    Ammo,
}

/// <summary>Una compra posible: armas, blindaje y equipo van al equipo; mutaciones, poderes y demás, a las habilidades.</summary>
public sealed record PurchaseOption(string Group, string Name, int Cost, bool IsSkill);

public sealed record CostLine(string Label, CostLineKind Kind, int Points = 0, int Quantity = 1);

/// <summary>Desglose del coste de una miniatura.</summary>
public sealed record UnitCost(IReadOnlyList<CostLine> Lines, int BulletPrice)
{
    public int Total => Lines.Sum(l => l.Points);

    public IEnumerable<CostLine> Unpriced => Lines.Where(l => l.Kind == CostLineKind.Unpriced);
}

/// <summary>
/// Calcula lo que cuesta una miniatura según el reglamento: coste base de la tropa,
/// más las armas, blindajes, equipo y extras comprados aparte, más las balas.
/// Lo que la tropa ya trae (equipo fijo, sus reglas especiales) no suma otra vez.
/// </summary>
public sealed partial class UnitCostCalculator(Rulebook book)
{
    /// <summary>Precio de una bala si el reglamento no lo diera (Equipo, pág. 3).</summary>
    public const int DefaultBulletPrice = 15;

    public int BulletPrice => BulletPriceIn(book);

    /// <summary>Precio de una bala según el equipo genérico del reglamento.</summary>
    public static int BulletPriceIn(Rulebook book) =>
        book.Gear.FirstOrDefault(g => g.FactionId is null && RulesText.Fold(g.Name) == "balas")?.Cost ?? DefaultBulletPrice;

    public UnitCost Calculate(Miniature member, string? factionId, string? subfactionId = null)
    {
        var troop = FindTroop(member.Role, factionId, subfactionId);
        var (baseCost, includedNames) = Breakdown(member, troop, factionId, subfactionId);
        var lines = new List<CostLine>
        {
            new(BaseLabel(member, troop), CostLineKind.Base, baseCost),
        };

        var included = includedNames.Select(Key).ToList();

        // Lo que ya va dentro de otra compra (las Garras de Garras envenenadas) no se paga dos veces.
        var inside = book.Factions.SelectMany(f => f.Extras.Concat(f.Subfactions.SelectMany(sub => sub.Extras)))
            .SelectMany(g => g.Items)
            .Where(i => i.Includes.Count > 0 && member.Skills.Any(s => SameItem(s, i.Name)))
            .SelectMany(i => i.Includes)
            .ToList();
        foreach (var name in member.Gear.Select(g => g.Name).Concat(member.Skills))
        {
            lines.Add(inside.Any(i => SameItem(i, name)) && !included.Contains(Key(name))
                ? new CostLine(name, CostLineKind.Included)
                : Line(name, included, troop, factionId, subfactionId));
        }

        var bullet = BulletPrice;
        if (member.Ammo > 0)
        {
            lines.Add(new CostLine("Balas", CostLineKind.Ammo, member.Ammo * bullet, member.Ammo));
        }

        // Lo que cuesta la mitad de la miniatura equipada se calcula al final, sobre todo lo demás.
        var half = lines.FindIndex(l => l.Kind == CostLineKind.Unpriced && HalfOfCarrier(troop, l.Label));
        if (half >= 0)
        {
            var rest = lines.Where((_, i) => i != half).Sum(l => l.Points);
            lines[half] = new CostLine(lines[half].Label, CostLineKind.Purchase, HalfUp(rest));
        }

        return new UnitCost(lines, bullet);
    }

    /// <summary>Guarda en la miniatura el total y el precio de bala con el que se ha calculado.</summary>
    public UnitCost Apply(Miniature member, string? factionId, string? subfactionId = null)
    {
        var cost = Calculate(member, factionId, subfactionId);
        var (baseCost, included) = Breakdown(member, FindTroop(member.Role, factionId, subfactionId), factionId, subfactionId);
        member.BaseCost = baseCost;
        member.Included = [.. included];

        member.Cost = cost.Total;
        member.BulletPrice = cost.BulletPrice;
        return cost;
    }

    /// <summary>
    /// Separa el coste base de las fichas de control en el de la tropa y el precio del equipo comprado aparte,
    /// para que ese equipo se vea con su precio y quitarlo baje el coste.
    /// </summary>
    public void SeparateBase(Miniature member, string? factionId, string? subfactionId = null)
    {
        if (member.BaseCost is null)
        {
            return;
        }

        var (baseCost, included) = Breakdown(member, FindTroop(member.Role, factionId, subfactionId), factionId, subfactionId);
        member.BaseCost = baseCost;
        member.Included = [.. included];
    }

    /// <summary>La mitad redondeando hacia arriba.</summary>
    public static int HalfUp(int points) => (points + 1) / 2;

    /// <summary>Si la tropa compra esto por la mitad de lo que vale ella equipada.</summary>
    public static bool HalfOfCarrier(Troop? troop, string name) =>
        troop is not null && troop.EquipmentOptions.Any(o => o.HalfOfCarrier && SameItem(o.Name, Parse(name).Name));

    /// <summary>Precio de una compra por su nombre, o nulo si el reglamento no le pone precio.</summary>
    public int? PriceOf(string name, string? factionId, string? subfactionId = null, string? troopName = null) =>
        Price(Parse(name).Name, FindTroop(troopName, factionId, subfactionId), factionId, subfactionId);

    /// <summary>
    /// Lo que puede comprar esta tropa según el reglamento: sus opciones de armas, blindaje y equipo,
    /// el equipo genérico de la facción y las listas propias con precio (mutaciones, poderes…).
    /// </summary>
    public IReadOnlyList<PurchaseOption> OptionsFor(string? troopName, string? factionId, string? subfactionId = null)
    {
        var options = new List<PurchaseOption>();
        var troop = FindTroop(troopName, factionId, subfactionId);
        if (troop is not null)
        {
            options.AddRange(Priced(troop.WeaponOptions, "Armas", false));
            options.AddRange(Priced(troop.ArmorOptions, "Blindaje", false));
            options.AddRange(Priced(troop.EquipmentOptions, "Equipo", false));
        }

        // Personalidades y mercenarios llevan el equipo cerrado.
        if (troop is not null && (troop.Personality || book.Factions.Any(f => f.IsMercenaries && f.Troops.Contains(troop))))
        {
            return options;
        }

        var faction = book.FindFaction(factionId);
        var subfaction = faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId);
        foreach (var owner in new[] { faction, subfaction }.OfType<FactionRules>())
        {
            options.AddRange(Priced(owner.GenericGear, "Equipo", false));
            options.AddRange(owner.Gear.Where(g => g.Cost is not null)
                .Select(g => new PurchaseOption("Equipo", g.Name, g.Cost!.Value, false)));
            foreach (var group in owner.Extras)
            {
                options.AddRange(group.Items.Where(i => i.Cost is not null)
                    .Select(i => new PurchaseOption(group.Title, i.Name, i.Cost!.Value, true)));
            }
        }

        return options.DistinctBy(o => (o.Group, Key(o.Name))).ToList();

        static IEnumerable<PurchaseOption> Priced(IEnumerable<PriceOption> source, string group, bool isSkill) =>
            source.Where(o => o.Cost is not null).Select(o => new PurchaseOption(group, o.Name, o.Cost!.Value, isSkill));
    }

    /// <summary>
    /// Coste base y lo que va incluido en él. Si el coste base guardado es el de la tropa más el precio exacto
    /// del equipo que trae aparte (fichas de control), se separa: la tropa a su coste y ese equipo con su precio.
    /// </summary>
    private (int Base, IReadOnlyList<string> Included) Breakdown(Miniature member, Troop? troop, string? factionId, string? subfactionId)
    {
        // Si no hay coste base guardado (miembros de antes), lo que ya llevaba se da por pagado.
        if (member.BaseCost is not { } stored)
        {
            return (member.Cost ?? 0, [.. member.Gear.Select(g => g.Name), .. member.Skills]);
        }

        if (troop is null || stored <= troop.Cost)
        {
            return (stored, member.Included);
        }

        var fixedItems = new[] { troop.Weapons, troop.Armor, troop.Equipment }
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Concat(troop.SpecialRules)
            .ToList();
        var own = new List<string>();
        var extra = 0;
        foreach (var name in member.Included)
        {
            if (fixedItems.Any(f => SameItem(f, name)))
            {
                own.Add(name);
                continue;
            }

            var (quantity, item) = Parse(name);
            if (Price(item, troop, factionId, subfactionId) is not { } each)
            {
                return (stored, member.Included);
            }

            extra += each * quantity;
        }

        return extra == stored - troop.Cost ? (troop.Cost, own) : (stored, member.Included);
    }

    private CostLine Line(string name, List<string> included, Troop? troop, string? factionId, string? subfactionId)
    {
        var key = Key(name);
        var index = included.IndexOf(key);
        if (index >= 0)
        {
            included.RemoveAt(index);
            return new CostLine(name, CostLineKind.Included);
        }

        var (quantity, item) = Parse(name);
        var price = Price(item, troop, factionId, subfactionId);
        return price is { } each
            ? new CostLine(name, CostLineKind.Purchase, each * quantity, quantity)
            : new CostLine(name, CostLineKind.Unpriced);
    }

    private int? Price(string name, Troop? troop, string? factionId, string? subfactionId)
    {
        var key = Key(name);
        if (key.Length == 0)
        {
            return null;
        }

        foreach (var candidates in Catalogs(troop, factionId, subfactionId))
        {
            var list = candidates.Where(c => c.Cost is not null).ToList();
            var exact = list.FirstOrDefault(c => c.Key == key) ?? list.FirstOrDefault(c => c.Key == Singular(key));
            if (exact is not null)
            {
                return exact.Cost;
            }

            var prefix = list.Where(c => key.StartsWith(c.Key + " ", StringComparison.Ordinal)).OrderByDescending(c => c.Key.Length).FirstOrDefault();
            if (prefix is not null)
            {
                return prefix.Cost + AddOns(key[prefix.Key.Length..], factionId, subfactionId);
            }
        }

        return null;
    }

    /// <summary>
    /// Lo que se paga aparte y va escrito junto al arma en las fichas: "Filo medio incrustado" es filo medio
    /// más Arma incrustada; "Rifle con mira telescópica" es rifle más Mira telescópica.
    /// </summary>
    private int AddOns(string rest, string? factionId, string? subfactionId)
    {
        var faction = book.FindFaction(factionId);
        var owners = new[] { faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId), faction }.OfType<FactionRules>();
        return owners.SelectMany(o => o.Gear)
            .Concat(book.Gear)
            .Where(g => g.Cost is not null && g.Requires.Count > 0)
            .DistinctBy(g => g.Name)
            .Where(g => g.Aliases.Append(g.Name).Any(a => (" " + rest + " ").Contains(" " + Key(a) + " ", StringComparison.Ordinal)))
            .Sum(g => g.Cost!.Value);
    }

    /// <summary>Dónde buscar precios, de lo más concreto a lo más genérico.</summary>
    private IEnumerable<IEnumerable<Priced>> Catalogs(Troop? troop, string? factionId, string? subfactionId)
    {
        if (troop is not null)
        {
            yield return troop.WeaponOptions.Concat(troop.ArmorOptions).Concat(troop.EquipmentOptions)
                .Select(o => new Priced(Key(o.Name), o.Cost));
        }

        var faction = book.FindFaction(factionId);
        var subfaction = faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId);
        foreach (var owner in new[] { subfaction, faction }.OfType<FactionRules>())
        {
            yield return owner.GenericGear.Select(o => new Priced(Key(o.Name), o.Cost))
                .Concat(owner.Extras.SelectMany(g => g.Items).Select(i => new Priced(Key(i.Name), i.Cost)))
                .Concat(owner.Rules.Select(r => new Priced(Key(r.Name), r.Cost)));
        }

        var weapons = faction is null ? book.WeaponsFor(factionId) : book.WeaponsFor(subfaction ?? faction);
        yield return weapons.OrderBy(w => w.FactionId is null ? 1 : 0).Select(w => new Priced(Key(w.Name), w.Cost))
            .Concat(book.Armors.Where(a => Fits(a.FactionId, a.SubfactionId)).OrderBy(a => a.FactionId is null ? 1 : 0).Select(a => new Priced(Key(a.Name), a.Cost)))
            .Concat(book.Gear.Where(g => Fits(g.FactionId, g.SubfactionId)).OrderBy(g => g.FactionId is null ? 1 : 0).Select(g => new Priced(Key(g.Name), g.Cost)));

        bool Fits(string? itemFaction, string? itemSubfaction) =>
            itemFaction is null || (itemFaction == factionId && (itemSubfaction is null || itemSubfaction == subfactionId));
    }

    /// <summary>La tropa del reglamento con ese nombre: de la subfacción, de la facción o mercenaria.</summary>
    public Troop? FindTroop(string? name, string? factionId, string? subfactionId = null)
    {
        var key = RulesText.Fold(name?.Trim());
        if (key.Length == 0)
        {
            return null;
        }

        var faction = book.FindFaction(factionId);
        var owners = new[] { faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId), faction }
            .Concat(book.Factions.Where(f => f.IsMercenaries))
            .OfType<FactionRules>();
        var guests = (faction?.GuestTroops ?? []).Select(RulesText.Fold).ToHashSet();
        var troop = owners.SelectMany(o => o.Troops).FirstOrDefault(t => RulesText.Fold(t.Name) == key)
            ?? (guests.Contains(key)
                ? book.Factions.Where(f => !f.IsMercenaries).SelectMany(f => f.Troops).FirstOrDefault(t => RulesText.Fold(t.Name) == key)
                : null);
        return troop is null ? null : book.InSubfaction(troop, faction?.Subfactions.FirstOrDefault(s => s.Id == subfactionId));
    }

    private static string BaseLabel(Miniature member, Troop? troop) =>
        troop is not null ? $"Coste base ({troop.Name})" : "Coste base";

    /// <summary>"2 pistolas" → (2, "pistolas"); "Bomba x3" → (3, "Bomba").</summary>
    public static (int Quantity, string Name) Parse(string name)
    {
        var text = name.Trim();
        if (LeadingCount().Match(text) is { Success: true } lead)
        {
            return (int.Parse(lead.Groups[1].Value, CultureInfo.InvariantCulture), lead.Groups[2].Value);
        }

        if (TrailingCount().Match(text) is { Success: true } trail)
        {
            return (int.Parse(trail.Groups[2].Value, CultureInfo.InvariantCulture), trail.Groups[1].Value);
        }

        return (1, text);
    }

    /// <summary>"pistolas" → "pistola", "cuchillos arrojadizos" → "cuchillo arrojadizo".</summary>
    internal static string Singular(string key) =>
        string.Join(' ', key.Split(' ').Select(w => w.Length > 3 && w.EndsWith('s') ? w[..^1] : w));

    /// <summary>Si dos nombres son el mismo objeto: "Pistolas" y "pistola", "Bomba (humo)" y "Bomba".</summary>
    public static bool SameItem(string? a, string? b)
    {
        var (left, right) = (Key(a), Key(b));
        return left.Length > 0 && (left == right || Singular(left) == Singular(right));
    }

    private static string Key(string? name) =>
        Spaces().Replace(Parenthesis().Replace(RulesText.Fold(name), " "), " ").Trim().TrimEnd('.');

    private sealed record Priced(string Key, int? Cost);

    [GeneratedRegex(@"^(\d+)\s*[x×]?\s+(.+)$")]
    private static partial Regex LeadingCount();

    [GeneratedRegex(@"^(.+?)\s*[x×]\s*(\d+)$")]
    private static partial Regex TrailingCount();

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex Parenthesis();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
