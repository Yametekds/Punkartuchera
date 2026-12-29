using System.Text.Json.Serialization;

namespace Punkartuchera.Core.Rules;

/// <summary>
/// Contenido del reglamento: reglas básicas, reglas especiales, equipo y facciones.
/// Se carga de los JSON de <c>Rules/Data</c> con <see cref="RulebookLoader"/>.
/// </summary>
public sealed class Rulebook
{
    public string Edition { get; set; } = string.Empty;

    public List<SourceDocument> Sources { get; set; } = [];

    public List<AttributeInfo> Attributes { get; set; } = [];

    public List<RuleSection> Sections { get; set; } = [];

    public List<SpecialRule> SpecialRules { get; set; } = [];

    /// <summary>Armas genéricas y de facción (estas con <see cref="Weapon.FactionId"/>).</summary>
    public List<Weapon> Weapons { get; set; } = [];

    public List<ArmorItem> Armors { get; set; } = [];

    public List<GearItem> Gear { get; set; } = [];

    /// <summary>Lo que cambia los Atributos y no se puede leer tal cual del texto de la regla o del objeto.</summary>
    public List<ModifierEntry> Modifiers { get; set; } = [];

    [JsonIgnore]
    public List<FactionRules> Factions { get; } = [];

    /// <summary>Fotos oficiales de las miniaturas, por tropa.</summary>
    [JsonIgnore]
    public List<OfficialMini> Minis { get; } = [];

    /// <summary>Listas preconfiguradas de las fichas de control oficiales.</summary>
    [JsonIgnore]
    public List<PresetList> Lists { get; } = [];

    public FactionRules? FindFaction(string? id) =>
        string.IsNullOrEmpty(id) ? null : Factions.FirstOrDefault(f => f.Id == id);

    private readonly Dictionary<(string Subfaction, string Troop), Troop> _subfactionTroops = [];

    /// <summary>
    /// La tropa tal como se recluta en una subfacción: si es de la facción madre y la subfacción le deja
    /// comprar armas o equipo propios (<see cref="FactionRules.TroopOptions"/>), una copia con esas opciones.
    /// </summary>
    public Troop InSubfaction(Troop troop, FactionRules? subfaction)
    {
        if (subfaction is null || subfaction.Troops.Contains(troop))
        {
            return troop;
        }

        var extra = subfaction.TroopOptions.FirstOrDefault(p => RulesText.Fold(p.Key) == RulesText.Fold(troop.Name)).Value ?? [];
        var armor = subfaction.TroopArmor.FirstOrDefault(p => RulesText.Fold(p.Key) == RulesText.Fold(troop.Name)).Value;
        if (extra.Count == 0 && armor is null && subfaction.WeaponNames.Count == 0)
        {
            return troop;
        }

        lock (_subfactionTroops)
        {
            if (!_subfactionTroops.TryGetValue((subfaction.Id, troop.Name), out var merged))
            {
                merged = troop.WithOptions(extra, subfaction.Weapons.Concat(Weapons)).Renamed(subfaction.WeaponNames, armor);
                _subfactionTroops[(subfaction.Id, troop.Name)] = merged;
            }

            return merged;
        }
    }

    /// <summary>Busca una subfacción por su id dentro de cualquier facción.</summary>
    public FactionRules? FindSubfaction(string? id) =>
        string.IsNullOrEmpty(id) ? null : Factions.SelectMany(f => f.Subfactions).FirstOrDefault(s => s.Id == id);

    public PresetList? FindList(string? id) =>
        string.IsNullOrEmpty(id) ? null : Lists.FirstOrDefault(l => l.Id == id);

    public SourceDocument? FindSource(string? id) =>
        string.IsNullOrEmpty(id) ? null : Sources.FirstOrDefault(s => s.Id == id);

    /// <summary>
    /// Busca una regla especial por nombre. "Retraso (2)" encuentra "Retraso (X)".
    /// </summary>
    public SpecialRule? FindSpecialRule(string name)
    {
        var key = RulesText.Fold(RulesText.StripParameter(name));
        return SpecialRules.FirstOrDefault(r => RulesText.Fold(RulesText.StripParameter(r.Name)) == key);
    }

    /// <summary>Armas que puede usar una facción: las genéricas más las suyas.</summary>
    public IEnumerable<Weapon> WeaponsFor(string? factionId)
    {
        var shared = FindFaction(factionId)?.SharedWeapons ?? [];
        return Weapons.Where(w => w.FactionId is null || w.FactionId == factionId || shared.Contains(w.Name));
    }

    /// <summary>
    /// Facciones y subfacciones que pueden usar un arma propia de facción: la dueña y las que la toman
    /// prestada. Una subfacción solo sale si su facción madre no está ya en la lista.
    /// </summary>
    public IReadOnlyList<FactionRules> WeaponUsers(Weapon weapon)
    {
        if (FindFaction(weapon.FactionId) is not { } owner)
        {
            return [];
        }

        var users = new List<FactionRules> { owner };
        users.AddRange(Factions.Where(f => f != owner && f.SharedWeapons.Contains(weapon.Name)));
        users.AddRange(Factions.SelectMany(f => f.Subfactions)
            .Where(s => s.SharedWeapons.Contains(weapon.Name) && !users.Any(u => u.Id == s.ParentId)));
        return users;
    }

    /// <summary>
    /// Armas de una facción o subfacción: las genéricas, las de la facción madre sin las
    /// exclusivas de otras subfacciones, y las prestadas de otras facciones.
    /// </summary>
    public IEnumerable<Weapon> WeaponsFor(FactionRules faction)
    {
        var parentId = faction.ParentId ?? faction.Id;
        var shared = faction.SharedWeapons.Concat(FindFaction(parentId)?.SharedWeapons ?? []).ToHashSet();
        return Weapons.Where(w => w.FactionId is null
            || (w.FactionId == parentId && (w.SubfactionId is null || w.SubfactionId == faction.Id))
            || shared.Contains(w.Name));
    }
}

public sealed class SourceDocument
{
    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    /// <summary>Material para imprimir o de apoyo (fichas, marcadores, listas de ejemplo) en vez de reglas.</summary>
    public bool Extra { get; set; }
}

public sealed class AttributeInfo
{
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Abbreviation { get; set; } = string.Empty;

    public int Min { get; set; }

    public int Max { get; set; } = 10;

    public int Default { get; set; }

    public string Description { get; set; } = string.Empty;
}

public sealed class RuleSection
{
    public string Id { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Source { get; set; }

    public int? Page { get; set; }

    public List<string> Keywords { get; set; } = [];

    /// <summary>Párrafos. Los que empiezan por "• " se muestran como lista.</summary>
    public List<string> Body { get; set; } = [];

    public RuleTable? Table { get; set; }
}

public sealed class RuleTable
{
    public List<string> Columns { get; set; } = [];

    public List<List<string>> Rows { get; set; } = [];
}

public sealed class SpecialRule
{
    public string Name { get; set; } = string.Empty;

    public string? Source { get; set; }

    public int? Page { get; set; }

    public string Text { get; set; } = string.Empty;

    [JsonIgnore]
    public string Slug => RulesText.Slug(Name);
}

public enum WeaponKind
{
    Melee,
    Ranged,
}

public sealed class Weapon
{
    public string Name { get; set; } = string.Empty;

    public WeaponKind Kind { get; set; }

    public int? Cost { get; set; }

    /// <summary>Modificador al Combate (solo cuerpo a cuerpo).</summary>
    public string? Combat { get; set; }

    /// <summary>Rangos corto/medio/largo en cm (solo a distancia).</summary>
    public string? Range { get; set; }

    public string Strength { get; set; } = string.Empty;

    public string Penetration { get; set; } = string.Empty;

    public List<string> Rules { get; set; } = [];

    public string? Source { get; set; }

    public int? Page { get; set; }

    /// <summary>No se combina con ninguna otra arma (Garras y dientes).</summary>
    public bool Alone { get; set; }

    /// <summary>Dispara una sola vez por partida, aunque no tenga la regla Usar y tirar (Cañón de mano).</summary>
    public bool SingleUse { get; set; }

    public string? Notes { get; set; }

    /// <summary>Nulo si es equipo genérico.</summary>
    [JsonIgnore]
    public string? FactionId { get; set; }

    /// <summary>Solo para esta subfacción.</summary>
    [JsonIgnore]
    public string? SubfactionId { get; set; }

    [JsonIgnore]
    public string Slug => RulesText.Slug(Name);
}

public sealed class ArmorItem
{
    public string Name { get; set; } = string.Empty;

    public string Armor { get; set; } = string.Empty;

    public int? Cost { get; set; }

    public List<string> Rules { get; set; } = [];

    public string? Source { get; set; }

    public int? Page { get; set; }

    public string? Notes { get; set; }

    [JsonIgnore]
    public string? FactionId { get; set; }

    /// <summary>Solo para esta subfacción.</summary>
    [JsonIgnore]
    public string? SubfactionId { get; set; }

    [JsonIgnore]
    public string Slug => RulesText.Slug(Name);
}

public sealed class GearItem
{
    public string Name { get; set; } = string.Empty;

    public int? Cost { get; set; }

    /// <summary>
    /// Se compra para la banda entera y no lo lleva ninguna miniatura (Gato parameño):
    /// se elige en la banda, no en la ficha de un miembro.
    /// </summary>
    public bool Band { get; set; }

    /// <summary>Equipo del reglamento básico que puede comprar cualquier tropa (si cumple <see cref="Requires"/>).</summary>
    public bool AnyTroop { get; set; }

    /// <summary>Cuántos puede haber como máximo en toda la banda (Gato parameño, Tótem…).</summary>
    public int? PerBand { get; set; }

    /// <summary>Se compra por unidades (balas especiales: "Precio por bala").</summary>
    public bool Each { get; set; }

    /// <summary>Cuántas unidades puede llevar una miniatura si se compra por unidades; sin dato, 3.</summary>
    public int? Max { get; set; }

    /// <summary>
    /// Solo se puede comprar si ya lleva una de estas armas (Arma incrustada: hoz, filo pequeño o filo medio)
    /// o un arma con esa regla (Bayoneta: "Arma de fuego").
    /// </summary>
    public List<string> Requires { get; set; } = [];

    /// <summary>Palabras que, en el nombre de lo que lleva, cuentan como este objeto ("incrustado").</summary>
    public List<string> Aliases { get; set; } = [];

    /// <summary>Con qué no se combina en la misma miniatura (un solo tipo de munición…), como en <see cref="NamedText.Bans"/>.</summary>
    public List<string> Bans { get; set; } = [];

    public string Text { get; set; } = string.Empty;

    public string? Source { get; set; }

    public int? Page { get; set; }

    [JsonIgnore]
    public string? FactionId { get; set; }

    /// <summary>Solo para esta subfacción.</summary>
    [JsonIgnore]
    public string? SubfactionId { get; set; }

    [JsonIgnore]
    public string Slug => RulesText.Slug(Name);
}

public sealed class FactionRules
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Source { get; set; }

    public int? Page { get; set; }

    public string Summary { get; set; } = string.Empty;

    /// <summary>Cómo se juega: estilo y puntos fuertes, resumidos de sus reglas.</summary>
    public string? Playstyle { get; set; }

    /// <summary>Reglas publicadas como beta.</summary>
    public bool Beta { get; set; }

    /// <summary>Mercenarios: no es una facción jugable, se unen a otras.</summary>
    public bool IsMercenaries { get; set; }

    public List<string> Restrictions { get; set; } = [];

    /// <summary>Las restricciones de creación de banda que se pueden comprobar (máximos, proporciones…).</summary>
    public List<BandLimit> Limits { get; set; } = [];

    public List<PriceOption> GenericGear { get; set; } = [];

    public List<NamedText> Rules { get; set; } = [];

    public List<Troop> Troops { get; set; } = [];

    public List<Weapon> Weapons { get; set; } = [];

    public List<ArmorItem> Armors { get; set; } = [];

    public List<GearItem> Gear { get; set; } = [];

    /// <summary>Listas propias: mutaciones, poderes psíquicos, artículos de coña…</summary>
    public List<ExtraGroup> Extras { get; set; } = [];

    /// <summary>Armas de otra facción que esta también puede usar (por nombre).</summary>
    public List<string> SharedWeapons { get; set; } = [];

    /// <summary>Subfacciones: equipo de la facción madre que no se puede comprar (todas las tropas o solo algunas).</summary>
    public List<GearBan> BannedGear { get; set; } = [];

    /// <summary>Subfacciones: listas de la facción madre que no se pueden comprar ("Artículos de coña").</summary>
    public List<string> BannedExtras { get; set; } = [];

    /// <summary>Tropas que no pueden comprar el equipo genérico de la facción.</summary>
    public List<string> NoGenericGear { get; set; } = [];

    /// <summary>
    /// Subfacciones: tropas de la facción madre que puede reclutar. Sus personalidades solo si se nombran
    /// (cuando la subfacción admite «una Personalidad» sin decir de quién).
    /// </summary>
    public List<string> BaseTroops { get; set; } = [];

    /// <summary>Subfacciones: nombre que reciben aquí las tropas de la facción madre ("Piltrafa" → "Ninja negro").</summary>
    public Dictionary<string, string> TroopNames { get; set; } = [];

    /// <summary>
    /// Subfacciones: armas o equipo propios que pueden comprar tropas de la facción madre
    /// ("Pueden usarlo los Pistones"), por nombre de tropa.
    /// </summary>
    public Dictionary<string, List<PriceOption>> TroopOptions { get; set; } = [];

    /// <summary>
    /// Subfacciones: nombre que reciben aquí las armas de la facción madre ("Maza ligera" → "Tonfa").
    /// Se ofrecen como "Tonfa (maza ligera)", con el mismo precio.
    /// </summary>
    public Dictionary<string, string> WeaponNames { get; set; } = [];

    /// <summary>Subfacciones: Blindaje de serie que sustituye al de la tropa de la facción madre, por nombre de tropa.</summary>
    public Dictionary<string, string> TroopArmor { get; set; } = [];

    /// <summary>Subfacciones: lo que sus reglas vetan no se ofrece ni bloqueado.</summary>
    public bool HideBanned { get; set; }

    /// <summary>No admite Mercenarios.</summary>
    public bool NoMercenaries { get; set; }

    /// <summary>Tropas de otras facciones que se pueden unir a esta (Caronte en la Banda del cómic).</summary>
    public List<string> GuestTroops { get; set; } = [];

    /// <summary>Si es una subfacción, la facción a la que pertenece.</summary>
    [JsonIgnore]
    public string? ParentId { get; set; }

    [JsonIgnore]
    public bool IsSubfaction => ParentId is not null;

    [JsonIgnore]
    public List<FactionRules> Subfactions { get; } = [];
}

public sealed class PriceOption
{
    /// <summary>Copia con otro nombre (armas renombradas en una subfacción).</summary>
    public PriceOption Named(string name)
    {
        var copy = (PriceOption)MemberwiseClone();
        copy.Name = name;
        return copy;
    }

    public string Name { get; set; } = string.Empty;

    public int? Cost { get; set; }

    /// <summary>El coste es por unidad (bombas, granadas…).</summary>
    public bool Each { get; set; }

    /// <summary>Tropas que no pueden comprarlo ("Todos menos los Subhumanos").</summary>
    public List<string> ExcludeTroops { get; set; } = [];

    public string? Notes { get; set; }

    /// <summary>
    /// En <see cref="FactionRules.TroopOptions"/>: la opción de la tropa a la que sustituye
    /// ("La honda sustituye a los cuchillos arrojadizos").
    /// </summary>
    public string? Replaces { get; set; }

    /// <summary>
    /// Se compra con la regla Escasa aunque el arma no la tenga ("cuestan el doble y ganan Escasa").
    /// </summary>
    public bool Scarce { get; set; }

    /// <summary>Cuántas puede llevar cada miniatura si se compra por unidades ("hasta 2 fieras").</summary>
    public int? Max { get; set; }

    /// <summary>
    /// No tiene precio fijo: cuesta la mitad de la miniatura con todo lo demás que lleva, redondeando
    /// hacia arriba (el Sidekick de Fuerza M).
    /// </summary>
    public bool HalfOfCarrier { get; set; }
}

/// <summary>
/// Un cambio a un Atributo que da un objeto, una compra o una regla, por su nombre. Sin <see cref="When"/>
/// cuenta siempre; con él solo en esa situación ("{item}" es el objeto que lleva la regla).
/// Con <see cref="Rival"/> no toca al miembro: es lo que sufre quien se enfrenta a él.
/// </summary>
public sealed class ModifierEntry
{
    public string Name { get; set; } = string.Empty;

    public string? Stat { get; set; }

    public int Delta { get; set; }

    public string? When { get; set; }

    public string? Rival { get; set; }

    /// <summary>Reglas del miembro que anulan este cambio ("Jinete experto" con Montada).</summary>
    public List<string> IgnoredBy { get; set; } = [];
}

public sealed class NamedText
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Otras de la misma lista que ya van dentro y no cuentan aparte (Garras envenenadas lleva las Garras).</summary>
    public List<string> Includes { get; set; } = [];

    public int? Cost { get; set; }

    /// <summary>Texto; los saltos de línea separan párrafos y las líneas con "• " son lista.</summary>
    public string Text { get; set; } = string.Empty;

    public RuleTable? Table { get; set; }

    /// <summary>
    /// Lo que la regla no deja llevar: nombres de objetos ("Arma incrustada"), reglas especiales
    /// que tenga el objeto ("Arma de fuego") o "Armas" y "Blindaje" para toda esa clase de equipo.
    /// </summary>
    public List<string> Bans { get; set; } = [];

    /// <summary>A quién se aplica una regla de facción o subfacción. Vacío: a todas las tropas.</summary>
    public List<string> Troops { get; set; } = [];

    /// <summary>Tropas a las que no se aplica ("Nadie salvo los Tenaceros…").</summary>
    public List<string> ExceptTroops { get; set; } = [];

    /// <summary>El veto es para el resto de la banda, no para quien tiene la regla (Imperdonable).</summary>
    public bool BansOthers { get; set; }

    /// <summary>Quien tiene la regla no está obligado a llevar arma.</summary>
    public bool WeaponOptional { get; set; }

    [JsonIgnore]
    public string Slug => RulesText.Slug(Name);
}

public sealed class Troop
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Tropa de la facción madre a la que sustituye esta versión de la subfacción.</summary>
    public string? Replaces { get; set; }

    public int Cost { get; set; }

    public int? Page { get; set; }

    public bool Personality { get; set; }

    /// <summary>Personalidad que compra su equipo por puntos como una tropa más (los Gorilas de los Nuevos Hijos).</summary>
    public bool OpenLoadout { get; set; }

    /// <summary>Atributos como texto ("4", "3 (5)", "-", "X"), por clave de <see cref="AttributeInfo"/>.</summary>
    public Dictionary<string, string> Stats { get; set; } = [];

    public string? WeaponRule { get; set; }

    /// <summary>Mínimo de armas que pide <see cref="WeaponRule"/> (0 si "Puede llevar…").</summary>
    public int? WeaponMin { get; set; }

    /// <summary>Máximo de armas que permite <see cref="WeaponRule"/>.</summary>
    public int? WeaponMax { get; set; }

    /// <summary>Armas fijas (personalidades).</summary>
    public string? Weapons { get; set; }

    public List<PriceOption> WeaponOptions { get; set; } = [];

    public string? Armor { get; set; }

    public List<PriceOption> ArmorOptions { get; set; } = [];

    public string? Equipment { get; set; }

    public List<PriceOption> EquipmentOptions { get; set; } = [];

    public string? Mutations { get; set; }

    public List<string> SpecialRules { get; set; } = [];

    public List<NamedText> Rules { get; set; } = [];

    /// <summary>Perfiles que la acompañan (mascota, fieras…).</summary>
    public List<SubProfile> Profiles { get; set; } = [];

    [JsonIgnore]
    public string Slug => RulesText.Slug(Name);

    public string Stat(string key) => Stats.TryGetValue(key, out var value) ? value : "-";

    /// <summary>
    /// Copia con opciones añadidas: las que nombran un arma de <paramref name="weapons"/> van a las armas
    /// y el resto al equipo. Si una sustituye a otra (<see cref="PriceOption.Replaces"/>), la otra se quita.
    /// </summary>
    public Troop WithOptions(IReadOnlyList<PriceOption> extra, IEnumerable<Weapon> weapons)
    {
        var weaponNames = weapons.Select(w => RulesText.Fold(w.Name)).ToHashSet();
        var replaced = extra.Where(o => o.Replaces is not null).Select(o => RulesText.Fold(o.Replaces)).ToHashSet();
        bool Kept(PriceOption o) => !replaced.Contains(RulesText.Fold(o.Name));

        var copy = (Troop)MemberwiseClone();
        copy.WeaponOptions = [.. WeaponOptions.Where(Kept), .. extra.Where(o => weaponNames.Contains(RulesText.Fold(o.Name)))];
        copy.ArmorOptions = [.. ArmorOptions.Where(Kept)];
        copy.EquipmentOptions = [.. EquipmentOptions.Where(Kept), .. extra.Where(o => !weaponNames.Contains(RulesText.Fold(o.Name)))];
        return copy;
    }

    /// <summary>
    /// Copia con las armas renombradas ("Maza ligera" → "Tonfa (maza ligera)", mismo precio) y, si se da,
    /// otro Blindaje de serie.
    /// </summary>
    public Troop Renamed(IReadOnlyDictionary<string, string> weaponNames, string? armor)
    {
        if (weaponNames.Count == 0 && armor is null)
        {
            return this;
        }

        var copy = (Troop)MemberwiseClone();
        copy.WeaponOptions = [.. WeaponOptions.Select(o => weaponNames.FirstOrDefault(p => RulesText.Fold(p.Key) == RulesText.Fold(o.Name)).Value is { } alias
            ? o.Named($"{alias} ({o.Name.ToLowerInvariant()})")
            : o)];
        copy.Armor = armor ?? Armor;
        return copy;
    }
}

public sealed class SubProfile
{
    public string Name { get; set; } = string.Empty;

    public Dictionary<string, string> Stats { get; set; } = [];

    public string Stat(string key) => Stats.TryGetValue(key, out var value) ? value : "-";
}

public sealed class ExtraGroup
{
    public string Title { get; set; } = string.Empty;

    public string? Intro { get; set; }

    /// <summary>Cuántas miniaturas de la banda pueden llevar la misma (Reliquias: 1, Mutaciones: 3).</summary>
    public int? PerBand { get; set; }

    /// <summary>Las que no cuentan para <see cref="PerBand"/>.</summary>
    public List<string> PerBandExcept { get; set; } = [];

    /// <summary>Las que cuentan media para <see cref="PerBand"/>: caben el doble (Catapulta infernal, una vez cada 2).</summary>
    public List<string> PerBandHalf { get; set; } = [];

    /// <summary>Quién puede comprar de esta lista y cuánto. Vacío: cualquier tropa que no tenga el equipo cerrado.</summary>
    public List<ExtraBuyer> Buyers { get; set; } = [];

    public int? Page { get; set; }

    public List<NamedText> Items { get; set; } = [];

    [JsonIgnore]
    public string Slug => RulesText.Slug(Title);
}

public enum BandLimitKind
{
    /// <summary>Como mucho <see cref="BandLimit.Max"/> miniaturas de esas tropas.</summary>
    Max,

    /// <summary>De cada una de esas tropas, no más miniaturas que el resto de la banda junta.</summary>
    NotMoreThanRest,

    /// <summary>De cada una de esas tropas, no más miniaturas que de las de <see cref="BandLimit.Than"/>.</summary>
    NotMoreThan,

    /// <summary>Una por cada fracción completa de <see cref="BandLimit.Points"/> puntos de la banda.</summary>
    PerPoints,

    /// <summary>Hasta <see cref="BandLimit.Max"/> por cada miniatura de <see cref="BandLimit.Than"/>.</summary>
    PerTroop,

    /// <summary>Cada tropa de la lista tiene que ser más numerosa que la siguiente, si esta aparece.</summary>
    Ladder,

    /// <summary>Personalidades (y Mercenarios si <see cref="BandLimit.Mercenaries"/>): como mucho <see cref="BandLimit.Max"/>.</summary>
    Characters,

    /// <summary>Ninguna tropa se repite.</summary>
    Unique,

    /// <summary>No pueden ir juntas las tropas de la lista.</summary>
    Exclusive,

    /// <summary>Las tropas de la lista solo pueden ir si en la banda hay alguna de <see cref="BandLimit.Than"/>.</summary>
    Requires,
}

/// <summary>Una restricción de creación de banda que la app puede comprobar.</summary>
public sealed class BandLimit
{
    public BandLimitKind Kind { get; set; }

    /// <summary>Tropas a las que se aplica, por su nombre en el reglamento.</summary>
    public List<string> Troops { get; set; } = [];

    /// <summary>Tropas con las que se comparan (NotMoreThan, PerTroop).</summary>
    public List<string> Than { get; set; } = [];

    public int Max { get; set; } = 1;

    public int Points { get; set; }

    /// <summary>Characters: los Mercenarios también cuentan.</summary>
    public bool Mercenaries { get; set; } = true;

    /// <summary>Characters: un mismo Mercenario no se repite.</summary>
    public bool DistinctMercenaries { get; set; }

    /// <summary>Characters: Personalidades que no ocupan hueco (el Abuelo va con la Familia de la Cabaña).</summary>
    public List<string> Except { get; set; } = [];

    /// <summary>La restricción tal y como se lee en la ficha de la facción.</summary>
    public string Text { get; set; } = string.Empty;
}

/// <summary>Equipo vetado en una subfacción, para todas las tropas o solo para algunas.</summary>
public sealed class GearBan
{
    public List<string> Names { get; set; } = [];

    /// <summary>Vacío: ninguna tropa.</summary>
    public List<string> Troops { get; set; } = [];
}

/// <summary>Una tropa que puede comprar de una lista propia, con sus límites.</summary>
public sealed class ExtraBuyer
{
    /// <summary>Nombre de la tropa, o "*" para cualquiera.</summary>
    public string Troop { get; set; } = string.Empty;

    /// <summary>Cuántas puede llevar como mínimo (aviso si no llega).</summary>
    public int Min { get; set; }

    /// <summary>Cuántas puede llevar como máximo.</summary>
    public int? Max { get; set; }

    /// <summary>Puntos máximos que puede gastar en la lista.</summary>
    public int? MaxPoints { get; set; }

    /// <summary>Puntos mínimos que tiene que gastar (aviso si no llega).</summary>
    public int MinPoints { get; set; }

    /// <summary>Si solo puede elegir algunas de la lista.</summary>
    public List<string> Only { get; set; } = [];
}

/// <summary>Una banda lista para jugar tal como viene en una ficha de control oficial.</summary>
public sealed class PresetList
{
    public string Id { get; set; } = string.Empty;

    public string FactionId { get; set; } = string.Empty;

    /// <summary>Subfacción de la ficha (Slashers); nula si es de la facción base.</summary>
    public string? SubfactionId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Url { get; set; }

    public List<PresetMember> Members { get; set; } = [];

    [JsonIgnore]
    public int Cost => Members.Sum(m => m.Cost);
}

public sealed class PresetMember
{
    /// <summary>Tipo de tropa de la facción (se usa para su perfil).</summary>
    public string Troop { get; set; } = string.Empty;

    /// <summary>Nombre impreso en la ficha si no coincide con la tropa ("Jefa", "Curtida"…).</summary>
    public string? Name { get; set; }

    public int Cost { get; set; }

    /// <summary>Atributos si la ficha los da modificados; si no, los de la tropa.</summary>
    public Dictionary<string, string>? Stats { get; set; }

    public List<string> Weapons { get; set; } = [];

    public string? Armor { get; set; }

    public List<string> Gear { get; set; } = [];

    /// <summary>Mutaciones, reglas o mejoras compradas.</summary>
    public List<string> Skills { get; set; } = [];

    /// <summary>Balas marcadas en la ficha de control. Ya van dentro de <see cref="Cost"/>.</summary>
    public int Ammo { get; set; }
}

public sealed class PresetListFile
{
    public List<PresetList> Lists { get; set; } = [];
}

/// <summary>Una miniatura oficial pintada, con la tropa a la que representa.</summary>
public sealed class OfficialMini
{
    /// <summary>Nombre de la tropa, personalidad o mercenario en el reglamento.</summary>
    public string Troop { get; set; } = string.Empty;

    public string FactionId { get; set; } = string.Empty;

    /// <summary>Si la tropa es propia de una subfacción.</summary>
    public string? SubfactionId { get; set; }

    /// <summary>Nombre de la miniatura en la tienda ("Ascua con escopeta").</summary>
    public string Name { get; set; } = string.Empty;

    public string Image { get; set; } = string.Empty;

    /// <summary>Página de la miniatura en la tienda oficial.</summary>
    public string? Url { get; set; }
}

public sealed class OfficialMiniFile
{
    public string Source { get; set; } = string.Empty;

    public string? SourceUrl { get; set; }

    public List<OfficialMini> Minis { get; set; } = [];
}
