using System.Text.Json.Serialization;

namespace Punkartuchera.Core.Maps;

/// <summary>Cuántas piezas de un tipo hay en un preset.</summary>
public sealed record PresetEntry(string TypeId, int Count);

/// <summary>
/// Chatarra de un jugador: qué piezas tiene y cuántas de cada una ("Mi caja de casa", "Mesa del club").
/// Los presets de la app (<see cref="BuiltIn"/>) no se editan ni se borran, pero se pueden duplicar.
/// </summary>
public sealed class TerrainPreset
{
    public const int MaxNameLength = 40;

    public const int MaxEntries = 30;

    public const int MaxCount = TerrainSelection.MaxPerType;

    /// <summary>Preset con la chatarra de siempre del generador.</summary>
    public const string RulebookId = "reglamento";

    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    [JsonIgnore]
    public bool BuiltIn { get; init; }

    public List<PresetEntry> Entries { get; set; } = [];

    public int CountOf(string typeId) => Entries.FirstOrDefault(e => e.TypeId == typeId)?.Count ?? 0;

    /// <summary>Copia editable, con otro identificador y "(copia)" en el nombre si hace falta.</summary>
    public TerrainPreset Duplicate(string id, string? name = null) => new()
    {
        Id = id,
        Name = Trim(name ?? $"{Name} (copia)"),
        Entries = Entries.ToList(),
    };

    public static string Trim(string name)
    {
        var clean = name.Trim();
        return clean.Length > MaxNameLength ? clean[..MaxNameLength].TrimEnd() : clean;
    }
}

/// <summary>
/// Pieza de escenografía hecha por el jugador. El tamaño de la Cobertura sale de la altura y el grado del
/// material, como en el reglamento (p. 17).
/// </summary>
public sealed class CustomTerrain
{
    public const int MaxNameLength = 30;

    public const int MaxNoteLength = 200;

    /// <summary>Lado máximo de una pieza: la mesa más grande del reglamento.</summary>
    public const int MaxSide = 120;

    public const int MaxHeight = 60;

    public const int MinSide = 1;

    /// <summary>Empiezan por "p" y no llevan guiones, para que quepan en el enlace del mapa junto a las del catálogo.</summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public TerrainShape Shape { get; set; } = TerrainShape.Rectangle;

    public int Width { get; set; } = 10;

    public int Depth { get; set; } = 10;

    /// <summary>Grosor de los brazos si es en L.</summary>
    public int Arm { get; set; }

    /// <summary>Altura en centímetros.</summary>
    public int Height { get; set; } = 4;

    public string MaterialId { get; set; } = "madera";

    /// <summary>Clave de la foto en el almacén de fotos del dispositivo. No sale del dispositivo salvo en la copia.</summary>
    public string? PhotoKey { get; set; }

    public string? Note { get; set; }

    public int Size => TerrainType.SizeForHeight(Height);

    public TerrainType ToType() => new(
        Id,
        Name,
        TerrainType.AbbreviationFor(Name),
        Width,
        Depth,
        Shape,
        Size,
        MaterialId,
        string.IsNullOrWhiteSpace(Note) ? null : Note,
        Shape == TerrainShape.L ? Arm : 0,
        Height,
        Custom: true);

    /// <summary>La misma pieza salvo la foto y la nota, que no viajan al compartir.</summary>
    public bool SameShapeAs(CustomTerrain other) =>
        Name == other.Name && Shape == other.Shape && Width == other.Width && Depth == other.Depth
        && (Shape != TerrainShape.L || Arm == other.Arm) && Height == other.Height && MaterialId == other.MaterialId;

    /// <summary>
    /// Por qué no se puede guardar la pieza, o null si está bien. Una pieza más grande que la mesa del
    /// reglamento no cabe en ningún mapa.
    /// </summary>
    public string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            return "Ponle nombre a la pieza.";
        }

        if (Width is < MinSide or > MaxSide || Depth is < MinSide or > MaxSide)
        {
            return $"Las medidas van de {MinSide} a {MaxSide} cm: más grande no cabe en ninguna mesa.";
        }

        if (Height is < 0 or > MaxHeight)
        {
            return $"La altura va de 0 a {MaxHeight} cm.";
        }

        if (Shape == TerrainShape.L && (Arm < MinSide || Arm >= Math.Min(Width, Depth)))
        {
            return "El grosor de los brazos de la L tiene que ser menor que el ancho y el fondo.";
        }

        return TerrainMaterial.Find(MaterialId) is null ? "Elige un material." : null;
    }

    /// <summary>Deja los textos y medidas dentro de los límites (para lo que llega de fuera).</summary>
    public void Tidy()
    {
        Name = Sharing.RivalBandSanitizer.CleanText(Name, MaxNameLength) is { Length: > 0 } name ? name : "Pieza";
        Note = Sharing.RivalBandSanitizer.CleanText(Note, MaxNoteLength) is { Length: > 0 } note ? note : null;
        Width = Math.Clamp(Width, MinSide, MaxSide);
        Depth = Math.Clamp(Depth, MinSide, MaxSide);
        Height = Math.Clamp(Height, 0, MaxHeight);
        Arm = Shape == TerrainShape.L ? Math.Clamp(Arm, MinSide, Math.Max(MinSide, Math.Min(Width, Depth) - 1)) : 0;
        if (!Enum.IsDefined(Shape))
        {
            Shape = TerrainShape.Rectangle;
        }

        if (TerrainMaterial.Find(MaterialId) is null)
        {
            MaterialId = "madera";
        }
    }

    public CustomTerrain Clone() => (CustomTerrain)MemberwiseClone();
}
