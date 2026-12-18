namespace Punkartuchera.Core.Rules;

/// <summary>
/// Catálogo de facciones, atributos y tipos de miembro sacado del reglamento oficial.
/// </summary>
public sealed class RulebookCatalog(Rulebook book) : IRulesCatalog
{
    private readonly HashSet<string> _officialPhotos = book.Minis.Select(m => m.Image).Where(i => i.Length > 0).ToHashSet(StringComparer.Ordinal);

    public Rulebook Book { get; } = book;

    public bool IsPlaceholder => false;

    public IReadOnlyList<Faction> Factions { get; } = book.Factions
        .Where(f => !f.IsMercenaries)
        .Select(f => new Faction(f.Id, f.Name, f.Summary))
        .ToList();

    public IReadOnlyList<StatDefinition> Stats { get; } = book.Attributes
        .Select(a => new StatDefinition(a.Key, a.Name, a.Abbreviation, a.Min, a.Max, a.Default))
        .ToList();

    public IReadOnlyList<string> Roles { get; } = book.Factions
        .SelectMany(f => f.Troops.Concat(f.Subfactions.SelectMany(s => s.Troops)))
        .Select(t => t.Name)
        .Distinct(StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    public Faction? FindFaction(string? id) =>
        string.IsNullOrEmpty(id) ? null : Factions.FirstOrDefault(f => f.Id == id);

    public bool IsOfficialPhoto(string? url) => url is not null && _officialPhotos.Contains(url);
}
