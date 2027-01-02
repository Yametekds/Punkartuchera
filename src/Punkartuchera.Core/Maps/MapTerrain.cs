namespace Punkartuchera.Core.Maps;

/// <summary>
/// Chatarra con la que se genera un mapa: el preset, el catálogo con sus piezas propias y lo que va en el enlace.
/// </summary>
/// <param name="Catalog">Catálogo de la app más todas las piezas propias conocidas para este mapa.</param>
/// <param name="Fingerprint">Dos letras del preset para el código corto; vacío en el preset de siempre.</param>
/// <param name="Payload">Preset empaquetado para el enlace y el QR; null en los presets de la app.</param>
/// <param name="Shared">Preset que ha llegado en el enlace y aún no está guardado en este móvil.</param>
/// <param name="Unknown">El enlace o el código piden un preset que este móvil no tiene y no lo traen.</param>
public sealed record MapTerrain(
    TerrainPreset Preset,
    ITerrainCatalog Catalog,
    string Fingerprint,
    string? Payload,
    DecodedPreset? Shared = null,
    bool Unknown = false)
{
    /// <summary>Código corto que se dicta: el del mapa y, si el preset no es el de siempre, sus dos letras.</summary>
    public string ShortCode(string code) => Fingerprint.Length == 0 ? code : $"{code}-{Fingerprint}";

    /// <summary>Piezas del preset, en el orden del preset, que existen en el catálogo.</summary>
    public IEnumerable<(TerrainType Type, int Count)> Entries =>
        Preset.Entries
            .Select(e => (Type: Catalog.FindType(e.TypeId), e.Count))
            .Where(e => e.Type is not null)
            .Select(e => (e.Type!, e.Count));

    /// <summary>
    /// Busca la chatarra de un mapa: primero entre los presets de la app y los del jugador por sus dos letras, y si
    /// no está, la que trae el enlace. Sin nada de eso, el preset de siempre.
    /// </summary>
    public static MapTerrain Resolve(ITerrainCatalog catalog, TerrainLibrary library, string? fingerprint, string? payload)
    {
        var own = new ExtendedTerrainCatalog(catalog, library.Pieces.Select(p => p.ToType()));
        var wanted = fingerprint?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(wanted))
        {
            foreach (var preset in catalog.Presets.Concat(library.Presets))
            {
                if (preset.Id != TerrainPreset.RulebookId && TerrainPresetCodec.Fingerprint(preset, library.FindPiece) == wanted)
                {
                    return For(preset, own, library);
                }
            }
        }

        if (TerrainPresetCodec.Decode(payload, own) is { Preset.Entries.Count: > 0 } shared)
        {
            var pieces = shared.Pieces.ToDictionary(p => p.Id);
            var sharedCatalog = new ExtendedTerrainCatalog(
                catalog,
                shared.Pieces.Select(p => p.ToType()).Concat(library.Pieces.Select(p => p.ToType())));
            var print = TerrainPresetCodec.Fingerprint(shared.Preset, pieces.GetValueOrDefault);
            return new MapTerrain(shared.Preset, sharedCatalog, print, TerrainPresetCodec.Encode(shared.Preset, pieces.GetValueOrDefault), shared);
        }

        return For(catalog.Presets[0], own, library) with { Unknown = !string.IsNullOrEmpty(wanted) };
    }

    public static MapTerrain For(TerrainPreset preset, ITerrainCatalog catalog, TerrainLibrary library)
    {
        if (preset.Id == TerrainPreset.RulebookId)
        {
            return new MapTerrain(preset, catalog, string.Empty, null);
        }

        var fingerprint = TerrainPresetCodec.Fingerprint(preset, library.FindPiece);
        return new MapTerrain(preset, catalog, fingerprint, preset.BuiltIn ? null : TerrainPresetCodec.Encode(preset, library.FindPiece));
    }

    /// <summary>
    /// Enlace relativo del generador ("mapa?…") sacado de un QR o un texto con la dirección entera. Null si no es un
    /// mapa de la app.
    /// </summary>
    public static string? MapLink(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > Matches.MatchMap.MaxQueryLength + 200)
        {
            return null;
        }

        var trimmed = text.Trim();
        int start;
        if (trimmed.StartsWith("mapa?", StringComparison.Ordinal))
        {
            start = 0;
        }
        else if (trimmed.IndexOf("/mapa?", StringComparison.Ordinal) is var slash and >= 0)
        {
            start = slash + 1;
        }
        else
        {
            return null;
        }

        var query = trimmed[(start + "mapa?".Length)..];
        return query.Split('&').Any(p => p.StartsWith("codigo=", StringComparison.Ordinal) || p.StartsWith("chatarra=", StringComparison.Ordinal))
            ? $"mapa?{query}"
            : null;
    }

    /// <summary>El preset empaquetado de un enlace del mapa, o el texto tal cual si no es un enlace (archivo).</summary>
    public static string? PayloadFrom(string? text)
    {
        if (MapLink(text) is { } link)
        {
            var pair = link["mapa?".Length..].Split('&').Select(p => p.Split('=', 2)).FirstOrDefault(p => p.Length == 2 && p[0] == "chatarra");
            return pair is null ? null : Uri.UnescapeDataString(pair[1]);
        }

        return text?.Trim();
    }

    /// <summary>Separa un código tecleado en el del mapa y las dos letras del preset ("K7Q2XM-P4").</summary>
    public static (string Code, string? Fingerprint)? SplitCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var parts = text.Split(['-', ' ', '·'], 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 2 && MapSeed.Normalize(parts[0]) is { Length: MapSeed.Length } seed && MapSeed.Normalize(parts[1]) is { Length: 2 } print)
        {
            return (seed, print);
        }

        var clean = MapSeed.Normalize(text);
        if (clean is null)
        {
            return null;
        }

        return clean.Length == MapSeed.Length + 2 ? (clean[..MapSeed.Length], clean[MapSeed.Length..]) : (clean, null);
    }
}
