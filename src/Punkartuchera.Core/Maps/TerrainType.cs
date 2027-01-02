namespace Punkartuchera.Core.Maps;

public enum TerrainShape
{
    Rectangle,
    Circle,

    /// <summary>Dos brazos en ángulo recto dentro de la huella; el grosor va en <see cref="TerrainType.Arm"/>.</summary>
    L,
}

/// <summary>
/// Tipo de elemento de escenografía. Las medidas son la huella sobre la mesa en centímetros; el
/// reglamento no fija huellas, así que son las de una pieza típica de ese tipo.
/// </summary>
/// <param name="Size">
/// Tamaño de la Cobertura según la altura (reglas, p. 17): 1 hasta unos 3 cm, 2 entre 3 y 6 cm,
/// 3 por encima. 0 es una zona a ras de suelo que no cubre (una charca, por ejemplo).
/// </param>
/// <param name="MaterialId">Material con el que arranca; cada jugador puede cambiarlo.</param>
/// <param name="Arm">Grosor de los brazos de una pieza en L, en centímetros.</param>
/// <param name="Height">Altura en centímetros, si se conoce (las piezas propias siempre la tienen).</param>
/// <param name="Custom">Pieza hecha por el jugador, no del catálogo.</param>
public sealed record TerrainType(
    string Id,
    string Name,
    string Abbreviation,
    int Width,
    int Depth,
    TerrainShape Shape,
    int Size,
    string MaterialId,
    string? Description = null,
    int Arm = 0,
    int Height = 0,
    bool Custom = false)
{
    public int Area => Width * Depth;

    /// <summary>Tamaño de la Cobertura por la altura (reglas, p. 17): hasta 3 cm es 1, hasta 6 cm es 2 y más es 3.</summary>
    public static int SizeForHeight(int height) => height switch
    {
        <= 0 => 0,
        <= 3 => 1,
        <= 6 => 2,
        _ => 3,
    };

    /// <summary>
    /// Siglas para el plano: la inicial de las dos primeras palabras con chicha ("Ruina grande" → RG)
    /// o las dos primeras letras si solo hay una ("Búnker" → BÚ).
    /// </summary>
    public static string AbbreviationFor(string name)
    {
        var words = name
            .Split([' ', '-', '_', '.', ',', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 2 || char.IsDigit(w[0]))
            .ToList();
        if (words.Count == 0)
        {
            words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        var text = words.Count switch
        {
            0 => "??",
            1 => words[0].Length >= 2 ? words[0][..2] : words[0],
            _ => $"{words[0][0]}{words[1][0]}",
        };
        return text.ToUpperInvariant();
    }
}

/// <summary>
/// Tamaño de mesa del reglamento (escenarios, p. 1 y 2) con su zona de despliegue y la escenografía
/// que pide la colocación reglada.
/// </summary>
/// <param name="ElementsBySize">Elementos recomendados de tamaño 1, 2 y 3, en ese orden.</param>
public sealed record BoardPreset(
    string Id,
    string Name,
    int Width,
    int Height,
    int DeploymentDepth,
    string Note,
    IReadOnlyList<int> ElementsBySize);
