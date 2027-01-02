namespace Punkartuchera.Core.Maps;

/// <summary>
/// Escenografía típica de un páramo punk, con los tamaños de mesa, zonas de despliegue y cantidades
/// de la colocación reglada del PDF de Escenarios (p. 1 y 2). El tamaño de cada pieza va por su
/// altura y el grado de Cobertura por su material, como en el reglamento (p. 17).
/// </summary>
public sealed class DefaultTerrainCatalog : ITerrainCatalog
{
    private static readonly TerrainType[] AllTypes =
    [
        new("ruina", "Casa derruida", "CD", 20, 15, TerrainShape.Rectangle, 3, "ladrillo", "Cuatro paredes medio en pie donde atrincherarse."),
        new("fabrica", "Nave oxidada", "NA", 25, 15, TerrainShape.Rectangle, 3, "chapagruesa", "Restos de fábrica del Mundo de Antaño."),
        new("chabola", "Chabola", "CH", 12, 12, TerrainShape.Rectangle, 3, "chapafina", "Chapas y palés clavados a lo bruto."),
        new("rocas", "Formación rocosa", "FR", 12, 10, TerrainShape.Circle, 2, "piedra", "Peñascos para parapetarse."),
        new("chatarra", "Montón de chatarra", "MC", 12, 8, TerrainShape.Rectangle, 2, "escombros", "Hierros retorcidos y cascotes."),
        new("maleza", "Maleza mutante", "MM", 10, 8, TerrainShape.Circle, 2, "vegetacion", "Matojos que ni los mutardos se comen."),
        new("coche", "Coche calcinado", "CC", 10, 5, TerrainShape.Rectangle, 1, "vehiculo", "Carrocería quemada, buena para agacharse."),
        new("barricada", "Barricada", "BA", 12, 3, TerrainShape.Rectangle, 1, "sacos", "Muro bajo de sacos."),
        new("bidones", "Bidones", "BI", 5, 5, TerrainShape.Circle, 1, "chapafina", "Un par de bidones. Mejor no dispararles."),
        new("charca", "Charca tóxica", "CT", 20, 20, TerrainShape.Circle, 0, "toxico", "Zona de Terreno contaminado como las de los escenarios."),

        // Piezas de la caja Killzone: Volkus de Kill Team. Las de los fortines salen de las reseñas de la caja;
        // las de las ruinas y escombros no están publicadas y son aproximadas.
        new("fortin", "Fortín con depósitos", "FD", 18, 13, TerrainShape.Rectangle, 3, "hormigon", "Búnker de una planta con tanques de combustible.", Height: 15),
        new("fortinalto", "Fortín de dos plantas", "F2", 19, 19, TerrainShape.Rectangle, 3, "hormigon", "Búnker con plantas a 7,5 y 15 cm.", Height: 19),
        new("ruinalgrande", "Ruina grande en L", "RG", 18, 18, TerrainShape.L, 3, "hormigon", "Esquina de edificio con planta alta.", Arm: 5, Height: 14),
        new("ruinalpeque", "Ruina pequeña en L", "RP", 12, 12, TerrainShape.L, 3, "ladrillo", "Esquina de pared derruida.", Arm: 4, Height: 8),
        new("escombrospesados", "Escombros pesados", "EP", 12, 8, TerrainShape.Rectangle, 2, "escombros", "Cascotes y vigas caídas.", Height: 5),
        new("escombrosligeros", "Escombros ligeros", "EL", 10, 6, TerrainShape.Rectangle, 1, "escombros", "Barricada baja de cascotes.", Height: 2),
    ];

    private static readonly TerrainPreset[] AllPresets =
    [
        new()
        {
            Id = TerrainPreset.RulebookId,
            Name = "Páramo reglamentario",
            BuiltIn = true,
            Entries =
            [
                new("ruina", 2), new("fabrica", 2), new("chabola", 2),
                new("rocas", 2), new("chatarra", 4), new("maleza", 2),
                new("coche", 2), new("barricada", 4), new("bidones", 4),
                new("charca", 2),
            ],
        },
        new()
        {
            Id = "volkus",
            Name = "Estilo Volkus (Kill Team)",
            BuiltIn = true,
            Entries =
            [
                new("fortin", 1), new("fortinalto", 1),
                new("ruinalgrande", 2), new("ruinalpeque", 2),
                new("escombrospesados", 2), new("escombrosligeros", 3),
            ],
        },
    ];

    private static readonly BoardPreset[] AllBoards =
    [
        new("90x90", "90×90", 90, 90, 15, "Hasta 400 puntos", [8, 6, 4]),
        new("120x120", "120×120", 120, 120, 30, "Más de 400 puntos", [10, 8, 6]),
    ];

    private static readonly Dictionary<string, Dictionary<string, int>> Defaults = new()
    {
        ["90x90"] = new()
        {
            ["ruina"] = 2, ["chabola"] = 2,
            ["rocas"] = 2, ["chatarra"] = 2, ["maleza"] = 2,
            ["coche"] = 2, ["barricada"] = 4, ["bidones"] = 2,
        },
        ["120x120"] = new()
        {
            ["ruina"] = 2, ["fabrica"] = 2, ["chabola"] = 2,
            ["rocas"] = 2, ["chatarra"] = 4, ["maleza"] = 2,
            ["coche"] = 2, ["barricada"] = 4, ["bidones"] = 4,
        },
    };

    public IReadOnlyList<TerrainType> Types => AllTypes;

    public IReadOnlyList<TerrainMaterial> Materials => TerrainMaterial.All;

    public IReadOnlyList<BoardPreset> Boards => AllBoards;

    public IReadOnlyList<TerrainPreset> Presets => AllPresets;

    public BoardPreset DefaultBoard => AllBoards[1];

    public IReadOnlyDictionary<string, int> DefaultCounts(BoardPreset board) =>
        Defaults.TryGetValue(board.Id, out var counts) ? counts : Defaults[DefaultBoard.Id];

    public TerrainType? FindType(string? id) => AllTypes.FirstOrDefault(t => t.Id == id);

    public TerrainMaterial? FindMaterial(string? id) => TerrainMaterial.Find(id);

    public BoardPreset? FindBoard(string? id) => AllBoards.FirstOrDefault(b => b.Id == id);
}
