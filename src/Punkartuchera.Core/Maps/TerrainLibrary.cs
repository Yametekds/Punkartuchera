using System.Text.Json.Serialization;

namespace Punkartuchera.Core.Maps;

/// <summary>Piezas y presets que ha hecho el jugador. Se guardan en el dispositivo y van en la copia de seguridad.</summary>
public sealed class TerrainLibrary
{
    public const int MaxPieces = 100;

    public const int MaxPresets = 30;

    private const string IdAlphabet = "abcdefghjkmnqrstuvwxyz23456789";

    private const int IdLength = 6;

    public List<CustomTerrain> Pieces { get; set; } = [];

    public List<TerrainPreset> Presets { get; set; } = [];

    public CustomTerrain? FindPiece(string? id) => Pieces.FirstOrDefault(p => p.Id == id);

    public TerrainPreset? FindPreset(string? id) => Presets.FirstOrDefault(p => p.Id == id);

    /// <summary>Quita la pieza y la saca de los presets que la llevaban.</summary>
    public void RemovePiece(string id)
    {
        Pieces.RemoveAll(p => p.Id == id);
        foreach (var preset in Presets)
        {
            preset.Entries.RemoveAll(e => e.TypeId == id);
        }
    }

    public void SavePiece(CustomTerrain piece)
    {
        var index = Pieces.FindIndex(p => p.Id == piece.Id);
        if (index >= 0)
        {
            Pieces[index] = piece;
        }
        else
        {
            Pieces.Add(piece);
        }
    }

    public void SavePreset(TerrainPreset preset)
    {
        var index = Presets.FindIndex(p => p.Id == preset.Id);
        if (index >= 0)
        {
            Presets[index] = preset;
        }
        else
        {
            Presets.Add(preset);
        }
    }

    /// <summary>"p" y seis letras o cifras que no estén ya usadas.</summary>
    public string NewPieceId(Random? random = null)
    {
        random ??= Random.Shared;
        string id;
        Span<char> chars = stackalloc char[IdLength];
        do
        {
            for (var i = 0; i < IdLength; i++)
            {
                chars[i] = IdAlphabet[random.Next(IdAlphabet.Length)];
            }

            id = $"p{new string(chars)}";
        }
        while (FindPiece(id) is not null);

        return id;
    }

    public static string NewPresetId() => Guid.NewGuid().ToString("N");

    public static bool IsPieceId(string? id) =>
        id is { Length: IdLength + 1 } && id[0] == 'p' && id.Skip(1).All(IdAlphabet.Contains);

    /// <summary>
    /// Guarda una chatarra que llega de otro jugador. Las piezas que ya existen iguales se reutilizan; si una
    /// choca con otra distinta del mismo identificador, la que llega se guarda con otro. Devuelve el preset guardado.
    /// </summary>
    public TerrainPreset Adopt(DecodedPreset shared)
    {
        var renamed = new Dictionary<string, string>();
        foreach (var piece in shared.Pieces)
        {
            var existing = FindPiece(piece.Id);
            if (existing is null)
            {
                Pieces.Add(piece.Clone());
            }
            else if (!existing.SameShapeAs(piece))
            {
                var copy = piece.Clone();
                copy.Id = NewPieceId();
                renamed[piece.Id] = copy.Id;
                Pieces.Add(copy);
            }
        }

        var preset = new TerrainPreset
        {
            Id = NewPresetId(),
            Name = shared.Preset.Name,
            Entries = shared.Preset.Entries.Select(e => e with { TypeId = renamed.GetValueOrDefault(e.TypeId, e.TypeId) }).ToList(),
        };
        Presets.Add(preset);
        return preset;
    }

    /// <summary>Deja todo dentro de los límites: lo que venga de una copia se trata como no fiable.</summary>
    public void Tidy(ITerrainCatalog catalog)
    {
        Pieces = (Pieces ?? []).OfType<CustomTerrain>()
            .Where(p => IsPieceId(p.Id))
            .DistinctBy(p => p.Id)
            .Take(MaxPieces)
            .ToList();
        foreach (var piece in Pieces)
        {
            piece.Tidy();
        }

        var known = Pieces.Select(p => p.Id).Concat(catalog.Types.Select(t => t.Id)).ToHashSet();
        Presets = (Presets ?? []).OfType<TerrainPreset>()
            .Where(p => !string.IsNullOrWhiteSpace(p.Id) && p.Id.Length <= 40)
            .DistinctBy(p => p.Id)
            .Take(MaxPresets)
            .ToList();
        foreach (var preset in Presets)
        {
            preset.Name = Sharing.RivalBandSanitizer.CleanText(preset.Name, TerrainPreset.MaxNameLength) is { Length: > 0 } name ? name : "Mi chatarra";
            preset.Entries = (preset.Entries ?? []).OfType<PresetEntry>()
                .Where(e => e.TypeId is not null && known.Contains(e.TypeId))
                .DistinctBy(e => e.TypeId)
                .Take(TerrainPreset.MaxEntries)
                .Select(e => e with { Count = Math.Clamp(e.Count, 0, TerrainPreset.MaxCount) })
                .ToList();
        }
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TerrainLibrary))]
public sealed partial class TerrainJsonContext : JsonSerializerContext;
