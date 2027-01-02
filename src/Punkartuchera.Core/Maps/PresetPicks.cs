namespace Punkartuchera.Core.Maps;

/// <summary>Qué piezas de un preset salen a la mesa.</summary>
public static class PresetPicks
{
    /// <summary>
    /// Lo que pide el reglamento para esa mesa (escenarios, p. 1 y 2) sacado de lo que hay en el preset: por cada
    /// tamaño se reparte entre los tipos disponibles, primero por parejas para que el mapa quede simétrico.
    /// El preset de siempre usa las cantidades de siempre.
    /// </summary>
    public static Dictionary<string, int> ForRules(TerrainPreset preset, ITerrainCatalog catalog, BoardPreset board)
    {
        if (preset.Id == TerrainPreset.RulebookId)
        {
            return new Dictionary<string, int>(catalog.DefaultCounts(board));
        }

        var picks = new Dictionary<string, int>();
        for (var size = 1; size <= 3; size++)
        {
            var wanted = board.ElementsBySize.ElementAtOrDefault(size - 1);
            var available = preset.Entries
                .Select(e => (Type: catalog.FindType(e.TypeId), e.Count))
                .Where(e => e.Type is not null && e.Type.Size == size && e.Count > 0)
                .OrderByDescending(e => e.Type!.Area)
                .ThenBy(e => e.Type!.Id, StringComparer.Ordinal)
                .Select(e => (Id: e.Type!.Id, e.Count))
                .ToList();

            foreach (var step in new[] { 2, 1 })
            {
                var progress = true;
                while (wanted >= step && progress)
                {
                    progress = false;
                    foreach (var (id, count) in available)
                    {
                        var taken = picks.GetValueOrDefault(id);
                        if (wanted >= step && count - taken >= step)
                        {
                            picks[id] = taken + step;
                            wanted -= step;
                            progress = true;
                        }
                    }
                }
            }
        }

        return picks;
    }

    /// <summary>Todas las piezas del preset.</summary>
    public static Dictionary<string, int> Everything(TerrainPreset preset) =>
        preset.Entries.Where(e => e.Count > 0).ToDictionary(e => e.TypeId, e => e.Count);

    /// <summary>
    /// Cuántas piezas de cada tamaño (índices 1 a 3) le faltan al preset para lo que pide el reglamento en esa mesa.
    /// Todo a cero si llega.
    /// </summary>
    public static int[] Missing(TerrainPreset preset, ITerrainCatalog catalog, BoardPreset board)
    {
        var have = new int[4];
        foreach (var entry in preset.Entries)
        {
            if (catalog.FindType(entry.TypeId) is { Size: >= 1 and <= 3 } type)
            {
                have[type.Size] += entry.Count;
            }
        }

        var missing = new int[4];
        for (var size = 1; size <= 3; size++)
        {
            missing[size] = Math.Max(0, board.ElementsBySize.ElementAtOrDefault(size - 1) - have[size]);
        }

        return missing;
    }
}

/// <summary>El catálogo de la app más las piezas propias que hagan falta para un mapa.</summary>
public sealed class ExtendedTerrainCatalog(ITerrainCatalog inner, IEnumerable<TerrainType> extra) : ITerrainCatalog
{
    private readonly TerrainType[] _types = inner.Types
        .Concat(extra.Where(t => inner.FindType(t.Id) is null).DistinctBy(t => t.Id))
        .ToArray();

    public IReadOnlyList<TerrainType> Types => _types;

    public IReadOnlyList<TerrainMaterial> Materials => inner.Materials;

    public IReadOnlyList<BoardPreset> Boards => inner.Boards;

    public BoardPreset DefaultBoard => inner.DefaultBoard;

    public IReadOnlyList<TerrainPreset> Presets => inner.Presets;

    public IReadOnlyDictionary<string, int> DefaultCounts(BoardPreset board) => inner.DefaultCounts(board);

    public TerrainType? FindType(string? id) => _types.FirstOrDefault(t => t.Id == id);

    public TerrainMaterial? FindMaterial(string? id) => inner.FindMaterial(id);

    public BoardPreset? FindBoard(string? id) => inner.FindBoard(id);
}
