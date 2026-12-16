namespace Punkartuchera.Core.Missions;

/// <summary>Fila de una tabla de misión: las caras del dado que la sacan y lo que pasa.</summary>
/// <param name="Label">Cómo sale en la tabla («1-3», «10», «Par»…).</param>
/// <param name="Faces">Caras del dado que caen en esta fila.</param>
/// <param name="Text">Lo que pasa, resumido.</param>
public sealed record MissionTableRow(string Label, IReadOnlyList<int> Faces, string Text);

/// <summary>Tabla de una misión que se resuelve con una tirada.</summary>
/// <param name="Title">Cuándo se tira.</param>
/// <param name="Die">Caras del dado (10, 8 o 6).</param>
/// <param name="Rows">Filas que cubren todas las caras.</param>
public sealed record MissionTable(string Title, int Die, IReadOnlyList<MissionTableRow> Rows)
{
    /// <summary>La fila que toca con <paramref name="face"/>.</summary>
    public MissionTableRow RowFor(int face) => Rows.First(r => r.Faces.Contains(face));
}

/// <summary>
/// Direcciones al azar de una misión: 1d10 con la rosa de ocho flechas de los escenarios
/// (1 arriba a la izquierda, 2 arriba y siguiendo el reloj hasta 8 a la izquierda).
/// </summary>
/// <param name="Who">Qué se mueve.</param>
/// <param name="HighNote">Qué pasa con 9 o 10, que no tienen flecha.</param>
public sealed record MissionDirection(string Who, string HighNote)
{
    public const int Arrows = 8;
}

/// <summary>Las tiradas propias de cada misión (oficiales y de la Punkomunidad), para la ventana «Suerte» de la partida.</summary>
public static class MissionLuck
{
    private const string Reroll = "Sin flecha: vuelve a tirar.";

    private static MissionTableRow R(string label, string text)
    {
        static int N(string text) => int.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        int[] faces = label switch
        {
            "Par" => [2, 4, 6, 8, 10],
            "Impar" => [1, 3, 5, 7, 9],
            _ when label.Split('-') is [var from, var to] => [.. Enumerable.Range(N(from), N(to) - N(from) + 1)],
            _ => [N(label)],
        };
        return new MissionTableRow(label, faces, text);
    }

    private static readonly Dictionary<string, IReadOnlyList<MissionTable>> TablesById = new(StringComparer.Ordinal)
    {
        ["cementerio-de-olvifantes"] =
        [
            new("Buscar perlas en un cadáver (por Acción)", 10,
            [
                R("1-6", "¡Perla!"),
                R("7-9", "Yacimiento agotado: aquí ya no se busca más."),
                R("10", "Puaaaaj. Tocas una glándula fecal y la mini cae Abatida en el acto."),
            ]),
            new("Buscar perlas en un excremento (por Acción)", 10,
            [
                R("1-4", "¡Perla!"),
                R("5-10", "Yacimiento agotado: aquí ya no se busca más."),
            ]),
        ],
        ["flipabobos"] =
        [
            new("¿Sale el lombriñón? (antes de recolectar)", 10,
            [
                R("1", "Nunca sale: recolecta tranquilo."),
                R("2", "Sale si es la 6.ª recolección o más en esa alcantarilla."),
                R("3-4", "Sale si es la 5.ª o más."),
                R("5", "Sale si es la 4.ª o más."),
                R("6-7", "Sale si es la 3.ª o más."),
                R("8", "Sale si es la 2.ª o más."),
                R("9-10", "Sale siempre. Todos los que toquen la alcantarilla tiran Agilidad: si pasan, se apartan 5 cm; si no, se los traga."),
            ]),
        ],
        ["mundo-vegano"] =
        [
            new("Ataque de la naturaleza (final de la Ronda de Agilidad 1, minis a 5 cm de un objetivo)", 10,
            [
                R("1-2", "La maleza la engulle: tirada de Dureza o fuera de la mesa, Abatida y sin marcador."),
                R("3-10", "La planta pasa de ti. Por ahora."),
            ]),
        ],
        ["sueltalo"] =
        [
            new("¿Se caga encima? (final de cada Turno, por cada mini con diarrea)", 10,
            [
                R("1", "Se caga si acaba el Turno 1 o cualquier otro. A partir de ahora, 1 Acción menos."),
                R("2", "Se caga si acaba el Turno 2 o uno posterior."),
                R("3", "Se caga si acaba el Turno 3 o uno posterior."),
                R("4", "Se caga si acaba el Turno 4 o uno posterior."),
                R("5", "Se caga si acaba el Turno 5 o el 6."),
                R("6", "Se caga si acaba el Turno 6."),
                R("7-10", "Aguanta, apretando el culo."),
            ]),
        ],
        ["vaya-caos"] =
        [
            new("Las órdenes de este Turno (tras mover los lameojetes)", 10,
            [
                R("1-2", "Cada objetivo controlado por una banda le da 1 punto."),
                R("3-4", "Cada miniatura enemiga Abatida da 1 punto."),
                R("5-8", "Cada mini capaz de controlar objetivos que gaste 1 Acción en usar un lameojetes da 1 punto. Pueden usar el mismo varios."),
                R("9-10", "Cada mini capaz de controlar objetivos que gaste 2 Acciones en aclararse las ideas da 1 punto."),
            ]),
        ],
        ["a-que-te-mato"] =
        [
            new("Llevar al Pollito (al empezar cada Turno)", 10,
            [
                R("1-5", "Sigue grogui. Tira palante."),
                R("6-10", "Se revuelve y le mete un ataque cuerpo a cuerpo a quien lo arrastra."),
            ]),
        ],
        ["al-rico-chisporrotazo"] =
        [
            new("Descarga de cada torreta (al empezar cada ronda)", 10,
            [
                R("1-2", "Radio de 5 cm desde la torreta: impacto de Fuerza 4 y Penetración 2. También a los de Electrificación."),
                R("3-5", "A 10 cm de la torreta, radio de 5 cm: al suelo boca arriba y suelta piezas o generadores. No afecta a Electrificación."),
                R("6-8", "A 20 cm de la torreta, radio de 10 cm: al suelo boca arriba y suelta piezas o generadores. No afecta a Electrificación."),
                R("9-10", "A 30 cm de la torreta, radio de 5 cm: al suelo boca arriba y sus piezas o generadores se desintegran. También a los de Electrificación."),
            ]),
        ],
        ["carino-he-mutado-a-los-ninos"] =
        [
            new("Mutación al bucear (reglas de Mutardos)", 10,
            [
                R("1", "Corredor."),
                R("2", "Rana."),
                R("3", "Capacitado."),
                R("4", "Miembros extra."),
                R("5", "Extremidad prensil."),
                R("6", "Cola afilada."),
                R("7", "Resistente."),
                R("8", "Proyectil orgánico."),
                R("9", "Sentidos aguzados."),
                R("10", "La que te salga de ahí. Máximo tres por mini."),
            ]),
        ],
        ["cazafantasmones"] =
        [
            new("Cazar un fantasmón (sin gastar acciones)", 10,
            [
                R("1-2", "La mochila revienta: el fantasmón huye 10 cm al azar y esa mini ya no caza más en toda la partida."),
                R("3-4", "Te posee: el rival controla ya mismo 1 acción de esa mini."),
                R("5-9", "¡Te pillé! Fantasmón a la mochila."),
                R("10", "¡De los gordos! Vale 2 puntos en vez de 1."),
            ]),
        ],
        ["cria-pavos-y-me-cagontusmuertos"] =
        [
            new("Un pavo te sobrevuela", 10,
            [
                R("1-5", "Cagada en los ojos: -1 al Disparo el resto de la partida."),
                R("6-10", "Cagada en brazos y manos, quema que te cagas: -1 al Combate el resto de la partida."),
            ]),
        ],
        ["el-gusano-ano"] =
        [
            new("Temblor (al empezar la activación de cada mini)", 10,
            [
                R("Par", "Nada, el gusano está a otra cosa."),
                R("1", "La mini resbala 10 cm hacia la flecha 1."),
                R("3", "La mini resbala 10 cm hacia la flecha 3."),
                R("5", "La mini resbala 10 cm hacia la flecha 5."),
                R("7", "La mini resbala 10 cm hacia la flecha 7."),
                R("9", "Tiembla, pero la mini no se mueve."),
            ]),
            new("Gases del gusano (al empezar el Turno, mini en un agujero)", 10,
            [
                R("1-8", "Sale disparada 20 cm hacia la flecha de ese número. Tirada de Agilidad al caer o pierde 1 de Dureza."),
                R("9-10", "La presión de los gases la abate."),
            ]),
        ],
        ["el-ultimo-concierto"] =
        [
            new("Acoples del autobús (al empezar cada ronda desde la 3)", 10,
            [
                R("1-2", "Las minis a 5 cm del autobús sueltan la caja. Recogerla otra vez pide acción y tirada de Técnica o Fuerza."),
                R("3-6", "Suena nítido un temazo de la banda. Nada más."),
                R("7-8", "Mareo: las minis en un radio de 5 cm llevan -1 a Fuerza y Combate este Turno."),
                R("9-10", "Pitido brutal: se desintegran las cajas cargadas fuera del autobús."),
            ]),
        ],
        ["fuegos-artifecales"] =
        [
            new("Abrir una caja misteriosa", 10,
            [
                R("1", "Revienta: impacto de Fuerza 4 y Penetración 4 a todo a 5 cm. Quien la abría queda tumbado si sobrevive. Fuera la caja."),
                R("2", "Fogonazo: quien la abría pierde 1 de Dureza para siempre."),
                R("3-9", "¡Fuego artifecal! Las minis a 20 cm que no estén trabadas se giran hacia la caja, flipando."),
                R("10", "¡De puta madre! Dentro había una bala para la mini."),
            ]),
        ],
        ["furbol"] =
        [
            new("Tirada de Público (una por Turno)", 10,
            [
                R("1", "Bomba de humo sobre un jugador al azar."),
                R("2", "Bomba de fuego sobre un jugador al azar."),
                R("3", "Bomba irradiada sobre un jugador al azar."),
                R("4", "Salen 2 mordedores: cada jugador coloca 1."),
                R("5", "Lanzan una motosierra a un jugador al azar."),
                R("6", "Sueltan un balón martinejo."),
                R("7", "Sueltan un balón punkicornio."),
                R("8", "Sueltan un balón galligarto."),
                R("9", "¡Sajarratas bibe! Cada Turno se tira para ver quién lo controla."),
                R("10", "Sale un Desmembrador: entra por un punto al azar y sale por otro. Todo el que pille su sombra cae tumbado y se come un impacto de Fuerza 7 sin armadura."),
            ]),
            new("Entrenador (una por equipo y Turno; dura este Turno)", 10,
            [
                R("1", "Un jugador con +3 a la Fuerza."),
                R("2", "Un jugador con +3 a la Precisión."),
                R("3", "+3 a la próxima parada del portero."),
                R("4", "Primeros auxilios a un jugador fuera de juego."),
                R("5", "Lanza un balón martinejo a un jugador."),
                R("6", "Mueve un jugador 20 cm."),
                R("7", "Pedrada a un jugador rival al azar: Fuerza 2, Penetración 2."),
                R("8", "Mueve un jugador 10 cm."),
                R("9", "Saca de suplente a un pocho."),
                R("10", "Polvo de Diego: un jugador con +3 a todo, y al acabar el Turno queda fuera de juego."),
            ]),
            new("Árbitro (tras zumbar a un rival con un arma)", 10,
            [
                R("1-2", "Impartiendo las reglas: piedrarjeta roja."),
                R("3-4", "Colleja: pierdes el arma."),
                R("5-7", "¡Cegato! Se hace el longuis."),
                R("8", "¿Qué haces con esto? Pierdes el arma y piedrarjeta amarilla."),
                R("9-10", "¡A tu casa! Pierdes el arma y piedrarjeta roja."),
            ]),
            new("Patear un punkicornio o un martinejo", 10,
            [
                R("1-5", "No pasa nada."),
                R("6-10", "¡Boom! O evoluciona."),
            ]),
            new("Por dónde salen mostros y balones", 10,
            [
                R("1-8", "Por un lateral al azar."),
                R("9", "Donde elija tu equipo."),
                R("10", "Donde elija el contrario."),
            ]),
        ],
        ["la-cabana-del-tio-pum"] =
        [
            new("Trampa del Tío Pum (al pasar a 5 cm)", 10,
            [
                R("1-3", "Esta vez no salta, pero sigue activa."),
                R("4-6", "Disparo a la mini con Precisión 4 sin modificadores, Fuerza 3 y Veneno (5)."),
                R("7-9", "Marcador de Fuego con Incendiaria (3) donde estaba la trampa."),
                R("10", "Plantilla de lágrima centrada en la mini: impacto de Fuerza 5 y Penetración 4 a todo lo que toque."),
            ]),
        ],
        ["la-casa-del-terror"] =
        [
            new("Collarín eléctrico (cada mini, al empezar el Turno)", 8,
            [
                R("1", "Calambrazo: su primera acción de movimiento se queda en la mitad."),
                R("2-8", "Nada, esta vez."),
            ]),
            new("Trampa del cofre (si fallas la tirada)", 6,
            [
                R("1-2", "Cuerda: colgado bocabajo sin moverse ni actuar hasta que un colega lo toque."),
                R("3-4", "Pinchos: cojo el resto de la partida. Chachi cuenta como chungo y chungo como pilachungo."),
                R("5-6", "Sierra: pierde un miembro a elegir. -2 al Combate y a la Dureza el resto de la partida."),
            ]),
        ],
        ["la-jungla-del-gasoil"] =
        [
            new("Ordeñar el árbol gasolinero", 10,
            [
                R("1-3", "Bidón de gasoil, cargado al momento."),
                R("4-5", "El árbol la bendice: +1 a la Fuerza hasta el final. Si muere, revienta como si llevara un bidón."),
                R("6-8", "Te azota con una rama: ataque de Fuerza 3 y Penetración 3."),
                R("9-10", "Se cabrea y se mueve 10 cm hacia donde apunte el dado. Aplasta con Fuerza 7 y Penetración 7 a quien pille."),
            ]),
        ],
        ["la-sombra-de-la-raptura"] =
        [
            new("Robar un huevo del nido", 10,
            [
                R("1-3", "Pillas el último huevo, pero la cagaste: ¡¡¡Rapturaaaa!!!"),
                R("4-10", "Todo bien. Parece que hay más."),
            ]),
            new("La vida se abre camino (final del Turno 6, por huevo)", 10,
            [
                R("1-9", "El huevo sigue siendo un huevo."),
                R("10", "Sale una raptura bebé: chequeo de Dureza. Si lo falla, la mini cae abatida y el bebé se pierde."),
            ]),
        ],
        ["la-taberna-de-nepe"] =
        [
            new("Flambeado: qué atributos toca", 10,
            [
                R("1", "Sin efecto."),
                R("2-4", "Combate / Disparo."),
                R("5-7", "Fuerza / Dureza."),
                R("8-10", "Agilidad / Técnica."),
            ]),
            new("Flambeado: cuál se queda a 1", 10,
            [
                R("Par", "El primero se queda a 1 y lo que pierde se suma al segundo."),
                R("Impar", "El segundo se queda a 1 y lo que pierde se suma al primero."),
            ]),
        ],
        ["el-craabnaval"] =
        [
            new("Rebuscar en un cofre (por Acción, 2 veces por mini)", 10,
            [
                R("1-2", "Carga de profundidad: F6 P6 a todas las minis a 5 cm, que pierden sus complementos. Ese cofre ya no se rebusca más."),
                R("3-5", "Pez putrefacto: el terreno chachi cuenta como chungo y −1 Ag. Con 2 peces, chachi y chungo como pila chungo y −2 Ag."),
                R("6-8", "Parche: −1 a Precisión y Combate. Con 2 parches, Precisión y Combate a 0. ¡Bravo!"),
                R("9", "Sombrero: +2 Técnica y +1 Combate. Con 2, +3 Técnica, +2 Combate y +1 Acción."),
                R("10", "Pollo de goma con polea: 1 Acción extra una vez por partida. Si te abaten, con 7+ en 1d10 el golpe se lo lleva el pollo."),
            ]),
        ],
        ["el-des-entierro-de-la-sardina"] =
        [
            new("Escarbar en un montón de ceniza (por Acción, +1 por pala gastada)", 10,
            [
                R("1-2", "Carga de no profundidad: F5 P5 a todas las minis en contacto. El montón se retira."),
                R("3-4", "No pasa nada."),
                R("5-6", "Un martinejo: colócalo y tira su movimiento al azar."),
                R("7-9", "¡Una sardina! Lo que buscabas."),
                R("10", "Pollo de goma con polea: 1 Acción extra una vez por partida; si te abaten, con 9+ en 1d10 el golpe se lo lleva el pollo. Con 11 o más gracias a las palas, carga de no profundidad."),
            ]),
        ],
        ["sus-huevos-gordos"] =
        [
            new("Coger un huevo del nido", 6,
            [
                R("1-2", "El baby cabroncete te muerde el culo: impacto de Fuerza 5 y Penetración 3. Huevo perdido."),
                R("3-6", "Huevo pillado: 1 punto si llega contigo al final."),
            ]),
        ],
    };

    private static readonly Dictionary<string, MissionDirection> DirectionsById = new(StringComparer.Ordinal)
    {
        ["abrazame-y-boom"] = new("Los punkicornios, 15 cm al empezar cada Turno", "Se quedan en su sitio aliviando el estómago: dejan un ascoiris."),
        ["gestion-de-estres"] = new("Los martinejos, 10 cm al empezar cada Turno", "No se mueve y evoluciona: marcador de evolución. Con tres, ¡plof! y fuera."),
        ["no-hay-huevos"] = new("Los galligartos, 10 cm dos veces al empezar cada Turno", "No se mueve y pone un huevo."),
        ["sondas-del-espacio-exterior"] = new("Los hombrecillos grises, 10 cm al empezar cada Turno", "Se teletransporta: tiráis 1d10 cada uno y el que gane lo pone donde quiera."),
        ["vampirizame"] = new("Los ojaldrones, 15 cm volando al empezar cada Turno", "Con 9 elige la dirección el jugador de la zona A; con 10, el de la zona B."),
        ["vaya-caos"] = new("Los lameojetes, 15 cm al empezar cada Turno", "Con 9 elige la dirección el jugador de la zona A; con 10, el de la zona B."),
        ["a-la-caza-del-marrano-mecanico"] = new("El Marrano Mecánico, dos veces al empezar cada Turno", Reroll),
        ["a-que-te-mato"] = new("El Pollito, 20 cm", Reroll),
        ["cazafantasmones"] = new("Los fantasmones, 1d10×2 cm antes de cada Turno", Reroll),
        ["chiqui-una-cerveza"] = new("Los parguelas", Reroll),
        ["cria-pavos-y-me-cagontusmuertos"] = new("Los pavos, 20 cm al empezar cada Turno", Reroll),
        ["demasiado-mutante-para-amar"] = new("Mutante Sue, 15 cm dos veces por Turno", "No se mueve, pero se cabrea: el siguiente Turno las consecuencias son peores."),
        ["el-gusano-ano"] = new("La mini que resbala o sale disparada", "No se desplaza (si salía disparada del agujero, la abaten los gases)."),
        ["furbol"] = new("Los balones, 10 cm al empezar cada Turno", Reroll),
        ["huelete-las-manos"] = new("El puerco, 10 cm al empezar cada Turno", Reroll),
        ["la-carabasera"] = new("La Carabasera, 10 cm", "Cae una carabasa más."),
        ["la-jungla-del-gasoil"] = new("El barril que rueda o el árbol cabreado", Reroll),
        ["la-punky-de-rojo"] = new("La Punky de rojo", Reroll),
        ["la-sombra-de-la-raptura"] = new("La mini que la cagó (1d10×5 cm)", Reroll),
        ["la-taberna-de-nepe"] = new("Los flambeados de Nepe", Reroll),
        ["los-cuatro-jinetes-del-paramo"] = new("Las motos, 15 cm en el primer Turno", Reroll),
        ["retrete-al-futuro"] = new("Los chupacabras, 15 cm al empezar cada Turno", "No se mueven, pero atacan igual."),
        ["salvad-la-punkanavidad"] = new("Santabot al colocarlo", Reroll),
        ["semillas-espaciales"] = new("Las semillas, 1d10×2 cm al empezar cada Turno", Reroll),
        ["sus-huevos-gordos"] = new("El Cabronosaurio", Reroll),
        ["la-comitiva-funesta"] = new("Las Viudas Lloronas, 20 cm al acabar las inspecciones de cada Turno", Reroll),
        ["el-des-entierro-de-la-sardina"] = new("El martinejo recién desenterrado", Reroll),
    };

    /// <summary>Tablas de la misión, en el orden del escenario.</summary>
    public static IReadOnlyList<MissionTable> TablesOf(Mission? mission) =>
        mission is not null && TablesById.TryGetValue(mission.Id, out var tables) ? tables : [];

    /// <summary>Direcciones al azar de la misión, o null si no las usa.</summary>
    public static MissionDirection? DirectionOf(Mission? mission) =>
        mission is not null ? DirectionsById.GetValueOrDefault(mission.Id) : null;

    /// <summary>Misiones con tablas o direcciones (para comprobar que existen).</summary>
    public static IEnumerable<string> KnownIds => TablesById.Keys.Concat(DirectionsById.Keys);

    /// <summary>Tira <paramref name="faces"/> caras.</summary>
    public static int Roll(int faces, Random? random = null) => (random ?? Random.Shared).Next(1, faces + 1);
}
