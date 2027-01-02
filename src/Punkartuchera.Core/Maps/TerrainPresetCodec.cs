using System.Text;

namespace Punkartuchera.Core.Maps;

/// <summary>Preset que llega en un enlace, un QR o un archivo, con las piezas propias que lleva.</summary>
public sealed record DecodedPreset(TerrainPreset Preset, IReadOnlyList<CustomTerrain> Pieces);

/// <summary>
/// Empaqueta un preset en pocos bytes para que quepa en el enlace del mapa y en un QR, igual que las bandas.
/// Las piezas del catálogo van por su identificador; las propias, con nombre, forma, medidas, altura y material.
/// La foto y la nota no viajan.
/// <para>Formato: versión, nombre, número de entradas y, por entrada, tipo (0 catálogo, 1 propia), sus datos y
/// cuántas hay. Textos con su largo delante en UTF-8. Todo en base64 apto para URL.</para>
/// </summary>
public static class TerrainPresetCodec
{
    private const byte Version = 1;

    private const byte Catalog = 0;

    private const byte Own = 1;

    /// <summary>Tope del texto que se acepta al leer, para no procesar cualquier cosa.</summary>
    public const int MaxTextLength = 4000;

    public static string Encode(TerrainPreset preset, Func<string, CustomTerrain?> findPiece) =>
        ToBase64Url(Pack(preset, findPiece));

    /// <summary>
    /// Dos letras que identifican el preset (nombre, piezas y cantidades) para el código corto del mapa. El mismo
    /// preset da las mismas letras en cualquier móvil.
    /// </summary>
    public static string Fingerprint(TerrainPreset preset, Func<string, CustomTerrain?> findPiece)
    {
        var hash = 2166136261u;
        foreach (var b in Pack(preset, findPiece))
        {
            hash = (hash ^ b) * 16777619u;
        }

        var alphabet = MapSeed.Alphabet;
        var value = (int)(hash % (uint)(alphabet.Length * alphabet.Length));
        return $"{alphabet[value / alphabet.Length]}{alphabet[value % alphabet.Length]}";
    }

    /// <summary>Lee un preset empaquetado. Devuelve null si no se entiende; lo que no encaja se descarta.</summary>
    public static DecodedPreset? Decode(string? text, ITerrainCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextLength || FromBase64Url(text) is not { } bytes)
        {
            return null;
        }

        try
        {
            var reader = new Reader(bytes);
            if (reader.Byte() != Version)
            {
                return null;
            }

            var preset = new TerrainPreset { Name = reader.Text() };
            var pieces = new List<CustomTerrain>();
            var count = reader.Byte();
            for (var i = 0; i < count; i++)
            {
                var kind = reader.Byte();
                string id;
                if (kind == Catalog)
                {
                    id = reader.Text();
                }
                else if (kind == Own)
                {
                    var piece = new CustomTerrain { Id = reader.Text() };
                    var shape = reader.Byte();
                    var material = reader.Byte();
                    piece.Shape = shape <= (byte)TerrainShape.L ? (TerrainShape)shape : TerrainShape.Rectangle;
                    piece.MaterialId = material < TerrainMaterial.All.Count ? TerrainMaterial.All[material].Id : "madera";
                    piece.Width = reader.Byte();
                    piece.Depth = reader.Byte();
                    piece.Arm = reader.Byte();
                    piece.Height = reader.Byte();
                    piece.Name = reader.Text();
                    if (!TerrainLibrary.IsPieceId(piece.Id))
                    {
                        reader.Byte();
                        continue;
                    }

                    piece.Tidy();
                    pieces.Add(piece);
                    id = piece.Id;
                }
                else
                {
                    return null;
                }

                var amount = Math.Clamp((int)reader.Byte(), 0, TerrainPreset.MaxCount);
                var known = kind == Own || catalog.FindType(id) is not null;
                if (known && preset.Entries.Count < TerrainPreset.MaxEntries && preset.Entries.All(e => e.TypeId != id))
                {
                    preset.Entries.Add(new PresetEntry(id, amount));
                }
            }

            preset.Name = Sharing.RivalBandSanitizer.CleanText(preset.Name, TerrainPreset.MaxNameLength) is { Length: > 0 } name ? name : "Chatarra del rival";
            var used = preset.Entries.Select(e => e.TypeId).ToHashSet();
            return new DecodedPreset(preset, pieces.Where(p => used.Contains(p.Id)).DistinctBy(p => p.Id).ToList());
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }

    private static byte[] Pack(TerrainPreset preset, Func<string, CustomTerrain?> findPiece)
    {
        var bytes = new List<byte> { Version };
        WriteText(bytes, preset.Name, TerrainPreset.MaxNameLength * 2);
        var entries = preset.Entries.Where(e => e.Count > 0).Take(TerrainPreset.MaxEntries).ToList();
        bytes.Add((byte)entries.Count);
        foreach (var entry in entries)
        {
            if (findPiece(entry.TypeId) is { } piece)
            {
                bytes.Add(Own);
                WriteText(bytes, piece.Id, 16);
                bytes.Add((byte)piece.Shape);
                bytes.Add((byte)Math.Max(0, TerrainMaterial.All.ToList().FindIndex(m => m.Id == piece.MaterialId)));
                bytes.Add(ToByte(piece.Width));
                bytes.Add(ToByte(piece.Depth));
                bytes.Add(ToByte(piece.Shape == TerrainShape.L ? piece.Arm : 0));
                bytes.Add(ToByte(piece.Height));
                WriteText(bytes, piece.Name, CustomTerrain.MaxNameLength * 2);
            }
            else
            {
                bytes.Add(Catalog);
                WriteText(bytes, entry.TypeId, 32);
            }

            bytes.Add(ToByte(entry.Count));
        }

        return [.. bytes];
    }

    private static byte ToByte(int value) => (byte)Math.Clamp(value, 0, byte.MaxValue);

    /// <summary>Texto con su largo delante, recortado sin partir caracteres.</summary>
    private static void WriteText(List<byte> bytes, string text, int maxBytes)
    {
        var data = Encoding.UTF8.GetBytes(text);
        var length = Math.Min(data.Length, maxBytes);
        while (length > 0 && length < data.Length && (data[length] & 0xC0) == 0x80)
        {
            length--;
        }

        bytes.Add((byte)length);
        bytes.AddRange(data.AsSpan(0, length).ToArray());
    }

    private static string ToBase64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? FromBase64Url(string text)
    {
        var base64 = text.Trim().Replace('-', '+').Replace('_', '/');
        base64 += (base64.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private sealed class Reader(byte[] data)
    {
        private int _position;

        public byte Byte() => _position < data.Length ? data[_position++] : throw new EndOfStreamException();

        public string Text()
        {
            var length = Byte();
            if (_position + length > data.Length)
            {
                throw new EndOfStreamException();
            }

            var text = Encoding.UTF8.GetString(data, _position, length);
            _position += length;
            return text;
        }
    }
}
