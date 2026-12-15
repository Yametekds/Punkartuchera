namespace Punkartuchera.Core.Missions;

/// <summary>Un atributo de un bicho tal como lo da el escenario (a veces con el valor modificado entre paréntesis).</summary>
public sealed record CreatureStat(string Label, string Value);

/// <summary>
/// Bicho o personaje que trae una misión con su propio perfil.
/// </summary>
/// <param name="Id">Identificador dentro de la misión; con el número de copia forma la clave de sus heridas.</param>
/// <param name="Name">Nombre como sale en el escenario.</param>
/// <param name="Count">Cuántos hay en la mesa.</param>
/// <param name="Stats">Atributos en el orden del escenario.</param>
/// <param name="Weapon">Arma o ataque, si tiene.</param>
/// <param name="Rules">Lo que hace, resumido.</param>
/// <param name="Toughness">Dureza para el contador de heridas; null si no se le puede abatir.</param>
public sealed record MissionCreature(
    string Id,
    string Name,
    int Count,
    IReadOnlyList<CreatureStat> Stats,
    string? Weapon,
    string Rules,
    int? Toughness)
{
    /// <summary>Clave de las heridas de una copia (empieza en 1) en <see cref="Matches.ActiveMatch.CreatureWounds"/>.</summary>
    public string WoundKey(string missionId, int copy) => $"{missionId}/{Id}/{copy}";
}

/// <summary>
/// Lo que las fichas de misión cuentan aparte del resumen: los bichos con perfil, la versión del escenario
/// y si da puntos por el objetivo de torneo (POT).
/// </summary>
public static class MissionDetails
{
    private static CreatureStat S(string label, object value) => new(label, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!);

    private static readonly Dictionary<string, IReadOnlyList<MissionCreature>> CreaturesById = new(StringComparer.Ordinal)
    {
        ["control-de-plagas"] =
        [
            new("mordedor", "Mordedor", 1,
                [S("C", 4), S("F", 4), S("D", 3), S("Pen", 2)],
                null,
                "Sale de la guarida cuando alguien falla la tirada de Técnica para destruirla y le mete un Combate en el acto. Del mordedor no te puedes Separar del Combate.",
                3),
        ],
        ["a-que-te-mato"] =
        [
            new("pollito", "Der Polliter (el Pollito)", 1,
                [S("C", 3), S("F", 2), S("D", 3), S("Bl", 1)],
                "Extremidades aviares: Combate +0, Fuerza +0, Penetración 1",
                "Se mueve 20 cm en la dirección del dado, como los martinejos, y asalta a quien tenga a esa distancia con +1 al Combate como mucho. ¡Te dije que te mataba!: cada mini que abate le da +1 a la Fuerza, hasta +3. Abatido se arrastra como un objetivo; quien lo lleva va como por terreno chungo y tira 1d10 al empezar cada Turno: con 6-10 se revuelve y ataca.",
                3),
        ],
        ["como-alma-que-lleva-el-diablo"] =
        [
            new("bestia-escoba", "Bestia escoba", 3,
                [S("C", 6), S("F", 6), S("D", 4), S("Pen", 2)],
                null,
                "Peana de 40 mm, Raudo, Todoterreno y Protección contra la contaminación. Salen de la línea de salida al final del Turno 2 y al empezar cada Turno mueven 15 cm por el recorrido y embisten al más cercano, delante o detrás. Si pueden, a varios a la vez. Los francotiradores nunca les disparan.",
                4),
            new("francotirador", "Francotiradores de los tejados", 1,
                [S("Prec", "4 (3+1 corta)")],
                "Pistola con munición infinita",
                "No se ven ni se les puede atacar. Pegan un tiro, uno por activación, a cada corredor que haga algo que no sea correr: asaltar, disparar, recargar, rapiñar, un hechizo…",
                null),
        ],
        ["cria-pavos-y-me-cagontusmuertos"] =
        [
            new("pavo", "Pavo Tope Peligroso", 4,
                [S("C", 2), S("F", 2), S("Pen", 1)],
                null,
                "Peana de 25 mm. Vuelan 20 cm en la dirección del dado al empezar cada Turno, ignorando escenografía y minis. A quien sobrevuelan le cagan encima: 1-5, −1 al disparo; 6-10, −1 al combate, para toda la partida. Defienden el nido si está a 20 cm como mucho. No se les puede matar ni asaltar.",
                null),
        ],
        ["el-libro-de-las-pesadillas"] =
        [
            new("psyco-killer", "Psyco Killer", 1,
                [S("C", 7), S("F", 6), S("Pen", 3)],
                "Filo medio",
                "Carga por la espalda a cada mini que coge una hoja del libro y, desde el Turno 3, a cada mini que abate a un rival. No se queda en la mesa.",
                null),
        ],
        ["la-punky-de-rojo"] =
        [
            new("punky-de-rojo", "La Punky de Rojo", 1,
                [S("AG", "5 (4)"), S("Acc", 2), S("C", 4), S("F", "4 (9)"), S("Pen", 8)],
                "Motosierra: Combustible (5); sin gasolina es una maza pesada. Recarga 5 cargas gastando una acción.",
                "Indestructible, peana de 25 mm, tamaño 1 y cobertura ligera. Se activa la primera de cada Turno desde el segundo y carga a por las minis del rival de quien la controle: la manda quien tenga más minis a 10 cm, con dos como mínimo. Si nadie la controla, mueve 10 cm al azar. Rapiña las entradas de quien descuartiza. Cada Turno tira 1d6: si sale igual o menos que el Turno, llega una amiga igual que ella.",
                null),
        ],
        ["los-cuatro-jinetes-del-paramo"] =
        [
            new("jinete", "Jinete del Páramo", 4,
                [S("C", 6), S("F", 4), S("Bl", 3)],
                "Gran machete amazónico (filo medio)",
                "En moto con Todoterreno y peana de 40 mm. En el Turno 1 mueven 15 cm al azar y luego 15 cm hacia la mini más cercana que aún tenga manos. Al tocarla tiran Combate (6): si pasa, le cortan la mano (−3 al Combate, −3 a la Precisión y −1 a la Agilidad). Cuero endurecido.",
                null),
        ],
        ["no-siento-las-piernas"] =
        [
            new("esbirro", "Esbirro de Pum Spencer", 1,
                [S("AG", 3), S("C", 4), S("F", 4), S("D", 3), S("Pen", 3)],
                "Filo medio (ya sumado a los atributos)",
                "Sin blindaje y con 1 sola acción. Salen 1d3+1 con cada 1 o 10 natural, a 1d10+2 cm del borde elegido. Al empezar cada Turno mueven 15 cm hacia la mini más cercana y la cargan si llegan.",
                3),
        ],
        ["salvad-la-punkanavidad"] =
        [
            new("santabot", "Santabot", 1,
                [S("C", 4), S("Prec", 4), S("F", 4), S("D", 5), S("Bl", 4)],
                "Cañón de caramelos, regalices y polvorones: 10/20/30, Fuerza 4, Penetración 3, a dos manos. A distancia no abate: derriba.",
                "No sale de 30 cm del centro. Activa el último, con 2 acciones, y una siempre es disparar al más cercano sin apuntar ni repetir objetivo. Solo pega cuerpo a cuerpo si lo asaltan. «Volveré»: si lo abaten, en su siguiente activación se levanta con una acción.",
                5),
        ],
        ["semillas-espaciales"] =
        [
            new("chuchulo", "Chuchulo", 1,
                [S("C", 7), S("F", 7), S("D", 5), S("Bl", 3)],
                "Chorrazo de plasma: impacto automático de Fuerza 6, Penetración 3 y Veneno 2 a todo lo que esté a 10 cm",
                "Peana de 60 mm en el centro. No se mueve ni asalta. Locura. Su blindaje no baja nunca. Dispara al final de cada Turno, después de las semillas.",
                5),
            new("semilla", "Semilla espacial", 6,
                [S("C", 4), S("F", 4), S("D", 3), S("Bl", 2)],
                "Chorro de plasma: impacto automático de Fuerza 3 y Penetración 2 a todo lo que esté a 10 cm",
                "Peana de 25 mm. Locura. No asaltan. Mueven 1d10×2 cm al azar al empezar cada Turno y disparan al final. Mientras Chuchulo viva, siempre vuelven a ser seis.",
                3),
        ],
        ["sus-huevos-gordos"] =
        [
            new("cabronosaurio", "Cabronosaurio", 1,
                [S("C", 10), S("F", 10), S("D", 10)],
                "Quita blindaje",
                "Peana de 10 cm. Al final de cada Turno se mueve con 3 acciones y Raudo hacia donde diga el dado. Nunca entra en las zonas de despliegue y atraviesa la escenografía. Combate con quien toque. Se le puede disparar y abatirlo da 3 puntos.",
                10),
        ],
    };

    private static readonly Dictionary<string, string> Versions = new(StringComparer.Ordinal)
    {
        ["a-la-caza-del-marrano-mecanico"] = "1.0", ["a-que-te-mato"] = "2.0", ["al-rico-chisporrotazo"] = "1.0",
        ["asalto-al-furgon-del-colacao"] = "1.0", ["barrio-sesico"] = "1.1", ["barritas-energeticas"] = "1.0",
        ["carino-he-mutado-a-los-ninos"] = "0.1", ["cazafantasmones"] = "1.0", ["chaman-fermin"] = "1.0",
        ["chiqui-una-cerveza"] = "0.1", ["cometas-energeticas"] = "0.1", ["como-alma-que-lleva-el-diablo"] = "2.0",
        ["cria-pavos-y-me-cagontusmuertos"] = "1.0", ["demasiado-mutante-para-amar"] = "0.4", ["el-almacen-olvidado"] = "1.0",
        ["el-chatarrero-perdido"] = "1.0", ["el-gusano-ano"] = "0.2", ["el-hacha-de-la-paz"] = "1.0",
        ["el-libro-de-las-pesadillas"] = "1.0", ["el-ultimo-concierto"] = "1.0", ["farmeo-de-aura-en-el-paramo"] = "1.0",
        ["fuegos-artifecales"] = "1.0", ["furbol"] = "0.1", ["huelete-las-manos"] = "1.0",
        ["la-cabana-del-tio-pum"] = "1.3", ["la-casa-del-terror"] = "1.0", ["la-fosa"] = "1.0",
        ["la-herencia-de-tia-brandine"] = "1.0", ["la-jungla-del-gasoil"] = "0.1", ["la-punky-de-rojo"] = "3.0",
        ["la-sombra-de-la-raptura"] = "1.0", ["la-taberna-de-nepe"] = "0.3", ["las-puertas-del-tio-rick"] = "1.0",
        ["lluvia-de-drones"] = "1.0", ["los-cuatro-jinetes-del-paramo"] = "0.2", ["majauchsuwi-awakens"] = "1.0",
        ["mata-mutila-quema"] = "0.1", ["ninos-dos-horas-de-digestion"] = "0.1", ["no-siento-las-piernas"] = "1.1",
        ["protege-tu-mierda"] = "1.0", ["retrete-al-futuro"] = "0.5", ["salvad-la-punkanavidad"] = "1.0",
        ["semana-santa-en-julio"] = "1.0", ["semillas-espaciales"] = "1.0", ["sus-huevos-gordos"] = "1.0",
        ["ya-tocaba-bano"] = "1.0", ["birra-helada"] = "1.0", ["el-camion-de-los-polos-de-uranio"] = "1.0",
        ["guirismog-y-la-piscina-radiactiva"] = "1.0", ["el-dia-que-me-cago-en-todos-tus-muertos"] = "2.0",
        ["la-carabasera"] = "2.0", ["la-rave-de-todos-tus-muertos"] = "2.0",
    };

    private static readonly HashSet<string> PotMissions = new(StringComparer.Ordinal)
    {
        "el-hacha-de-la-paz", "la-sombra-de-la-raptura", "majauchsuwi-awakens",
    };

    /// <summary>Bichos con perfil de la misión, en el orden del escenario; vacío si no trae ninguno.</summary>
    public static IReadOnlyList<MissionCreature> CreaturesOf(Mission? mission) =>
        mission is not null && CreaturesById.TryGetValue(mission.Id, out var creatures) ? creatures : [];

    /// <summary>Versión del escenario («1.0»), en los que la indican.</summary>
    public static string? VersionOf(Mission mission) => Versions.GetValueOrDefault(mission.Id);

    /// <summary>Si da 2 puntos por el objetivo de torneo (POT).</summary>
    public static bool ScoresPotObjective(Mission mission) => PotMissions.Contains(mission.Id);

    /// <summary>Misiones con datos aquí, para comprobar que todas existen en el catálogo.</summary>
    public static IEnumerable<string> KnownIds => CreaturesById.Keys.Concat(Versions.Keys).Concat(PotMissions);
}
