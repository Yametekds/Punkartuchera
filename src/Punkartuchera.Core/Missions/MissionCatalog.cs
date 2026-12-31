namespace Punkartuchera.Core.Missions;

/// <summary>
/// Publicación de la que sale una misión que no viene en el PDF de Escenarios (un torneo, un escenario suelto...).
/// Se marca en la ficha con una pegatina con su ilustración, su nombre y el año.
/// </summary>
/// <param name="Id">Identificador estable; la pegatina es <c>img/misiones/pegatina-{Id}.webp</c>.</param>
/// <param name="Name">Nombre tal como sale en la pegatina y en la ficha.</param>
/// <param name="Year">Año en que salió.</param>
/// <param name="Pdf">PDF público de la web oficial, si lo hay.</param>
/// <param name="Community">Escenarios no oficiales hechos por la comunidad de jugadores.</param>
public sealed record MissionSource(string Id, string Name, int Year, string? Pdf, bool Community = false);

/// <summary>De qué misiones sale la misión al azar.</summary>
public enum MissionPool
{
    /// <summary>Las oficiales: el PDF de Escenarios, torneos y escenarios sueltos de la web.</summary>
    Official,

    /// <summary>Solo las de la comunidad.</summary>
    Community,

    /// <summary>Todas.</summary>
    All,
}

/// <summary>
/// Misión (escenario). Solo lleva un resumen propio y la página: las reglas completas se leen en el PDF.
/// </summary>
/// <param name="Id">Identificador estable, el que se guarda en la partida.</param>
/// <param name="Name">Nombre del escenario tal como sale en el PDF.</param>
/// <param name="Page">Página del PDF de Escenarios.</param>
/// <param name="Summary">De qué va, en una o dos frases.</param>
/// <param name="Scoring">Cómo se consiguen los puntos, resumido.</param>
/// <param name="ContaminatedZones">Zonas de Terreno contaminado que se colocan; null si las pone la organización.</param>
/// <param name="Source">De dónde sale si no es del PDF de Escenarios.</param>
/// <param name="HasArt">Si hay foto en <c>img/misiones/</c>.</param>
/// <param name="HasMap">Si además de la foto hay plano de colocación.</param>
/// <param name="Author">Quién firma el escenario, en los de la comunidad.</param>
/// <param name="Campaign">Minicampaña a la que pertenece, si es de una. Se puede jugar suelta igual.</param>
/// <param name="CampaignStep">Posición dentro de la minicampaña, empezando por 1.</param>
/// <param name="Pages">Páginas que ocupa en su documento, empezando por <paramref name="Page"/>.</param>
public sealed record Mission(
    string Id,
    string Name,
    int Page,
    string Summary,
    string Scoring,
    int? ContaminatedZones,
    MissionSource? Source = null,
    bool HasArt = true,
    bool HasMap = true,
    string? Author = null,
    string? Campaign = null,
    int? CampaignStep = null,
    int Pages = 1)
{
    /// <summary>Si se puede enseñar el plano.</summary>
    public bool ShowsMap => HasArt && HasMap;

    /// <summary>Si es de la comunidad y no oficial.</summary>
    public bool IsCommunity => Source is { Community: true };
}

/// <summary>
/// Las 18 misiones del PDF oficial de Escenarios, en el orden del PDF; detrás las de otras
/// publicaciones oficiales (torneos y escenarios sueltos), por fecha, y al final las de la comunidad,
/// en el orden de su recopilatorio. Las oficiales duran 6 Turnos, usan el despliegue normal y gana quien tenga más puntos.
/// </summary>
public static class MissionCatalog
{
    /// <summary>PDF oficial de Escenarios (el mismo que la fuente "escenarios" de core.json).</summary>
    public const string PdfUrl = "https://punkapocalyptic.com/wp-content/uploads/2025/08/Escenarios_.pdf";

    /// <summary>Torneo Punkachopo 2026 (Gijón): su dossier no está colgado en la web.</summary>
    public static MissionSource Punkachopo2026 { get; } = new("punkachopo-2026", "Punkachopo", 2026, null);

    /// <summary>Escenario suelto de Halloween (el mismo que la fuente "punkalabazas" de core.json).</summary>
    public static MissionSource Punkalabazas { get; } =
        new("punkalabazas", "Punkalabazas", 2026, "https://punkapocalyptic.com/descargasweb/Punkalabazas.pdf");

    /// <summary>Freak Wars 2026: su dossier de escenarios no está colgado en la web.</summary>
    public static MissionSource FreakWars2026 { get; } = new("freak-wars-2026", "Freak Wars", 2026, null);

    /// <summary>Recopilatorio «Escenarios de la Punkomunidad» (v1.5, 2025): escenarios no oficiales de la comunidad.</summary>
    public static MissionSource Punkomunidad { get; } = new("punkomunidad", "Punkomunidad", 2025, null, Community: true);

    public static IReadOnlyList<Mission> All { get; } =
    [
        new("abrazame-y-boom", "Abrázame y boom", 5,
            "Cinco punkicornios pirados corretean por la mesa. Achúchalos con una prueba de Técnica y reza para que no te revienten en toda la jeta.",
            "5 por cada punkicornio que lleves encima y 1 por cada ascoiris. Si revienta, mala suerte, colega.", 2),
        new("agente-toxico", "Agente tóxico", 6,
            "Debajo de un vertedero que apesta a muerte hay chatarra de la buena. A cavar con la Dureza por delante, y el que falle, a tragar veneno.",
            "5 por la pila del centro destapada y en tus manos, 2 por cada una de las otras.", 1),
        new("agua-pura", "Agua pura", 7,
            "Seis pozos del mundo de antes que todavía echan agua sin mierda. Arráncalos con Técnica, no te los cargues como un melón y plántate al lado.",
            "Por pozo que controles: 3 si funciona, 1 si sigue parado y ni las gracias si lo has roto.", 2),
        new("cementerio-de-olvifantes", "Cementerio de olvifantes", 8,
            "A meter la zarpa entre huesos de olvifante y montañas de mierda buscando perlas. Cada Acción es una tirada en la tabla, y alguna te deja tieso.",
            "1 por cada perla que lleve tu peña al acabar.", 1),
        new("control-de-plagas", "Control de plagas", 9,
            "Los mordedores han montado su chabola en las alcantarillas. Revienta los nidos con Técnica; como la cagues, sale uno con ganas de cena.",
            "2 por cada nido reventado que controle tu banda.", 1),
        new("flipabobos", "Flipabobos", 10,
            "Seis alcantarillas llenas de setas que te ponen fino. Cuantas más dosis pillas, más se despierta el lombriñón, que se zampa al primer pringao que pille.",
            "1 por dosis, en el acto. Colocarse cuenta.", 2),
        new("gasofa-barata", "Gasofa barata", 11,
            "Chatarras con ruedas tiradas en el centro y algo de gasofa dentro. Dos de los tuyos cargan con los bidones y van chupando de los depósitos como garrapatas.",
            "Gana quien acabe con más gasofa en los bidones. Ni una gota más que el rival y a llorar.", 1),
        new("gestion-de-estres", "Gestión de estrés", 12,
            "Seis martinejos sueltos que van a su bola, evolucionan y acaban petando. Pilla todos los que puedas antes de que te estallen en las manos.",
            "1 por martinejo que lleves y 1 más por cada marcador de evolución que tenga.", 1),
        new("hacerse-fuerte", "Hacerse fuerte", 13,
            "Seis posiciones: dos en cada despliegue y dos en el centro. Toca demostrar quién manda en el barrio plantándote en el salón del rival.",
            "Cada Turno, por posición que controles: 1 en el centro y 3 en casa del rival. La tuya no cuenta, cobarde.", 1),
        new("mundo-vegano", "Mundo vegano", 14,
            "Mesa hasta arriba de matojos y seis matorrales con comida de verdad, de la que no brilla. Lo malo es que algo vive dentro y se lleva al que se arrima.",
            "1 por matorral controlado al final de cada Turno.", 1),
        new("no-hay-huevos", "No hay huevos", 15,
            "Cuatro galligartos salen del centro cagando huevos por todas partes. A cazar bichos y huevos, que la tortilla no se hace sola.",
            "1 por galligarto y 3 por cada huevo que lleve tu banda.", 2),
        new("rat-pack", "Rat pack", 16,
            "Hay que llevar a cuestas al viejo Sajarratas, que no se tiene en pie ni borracho, y de paso vigilar las cuatro posiciones alrededor del centro.",
            "1 por posición vigilada cada Turno; al final, 5 si el viejo es tuyo y 3 más si lo tienes en tu despliegue.", 1),
        new("sondas-del-espacio-exterior", "Sondas del espacio exterior", 17,
            "Se ha estrellado un platillo en mitad de la mesa y los marcianos que quedan disparan a todo lo que se mueve. Desguázalo antes de que algún listo apriete el botón rojo.",
            "1 por pieza normal y 3 por pieza chula.", 2, Pages: 2),
        new("sueltalo", "Suéltalo", 19,
            "Tres de los tuyos van con un apretón de los que hacen historia y solo hay tres truñaderos en el centro. Corre, que no llegas.",
            "5 por soltarlo en un truñadero, 2 por hacerlo donde pille y −1 por cada accidente en los pantalones.", 1),
        new("sujetame-el-cubata", "Sujétame el cubata", 20,
            "Seis posiciones que plantáis vosotros mismos: cuanto más cerca del rival, más valen y más fácil es que te partan la cara por ellas.",
            "Cada Turno, por posición controlada: de 1 en tu despliegue a 5 en las narices del rival.", 2),
        new("vampirizame", "Vampirízame", 21,
            "Tres ojaldrones revolotean buscando cuello. Hay que pegárselos encima aunque te dejen seco de Dureza, que se venden caros.",
            "1 por cada ojaldrón que lleves y 1 por cada chupetón que haya dado.", 2),
        new("vaya-caos", "Vaya caos", 22,
            "Nadie se entera de las órdenes y hay dos lameojetes sueltos liándola. Cada Turno un dado decide qué puntúa: objetivos, bajas, lameojetes o despejarse la cabeza.",
            "Lo que diga la tabla de cada Turno, con un tope de 3 por Turno. Ni más ni menos.", 2),
        new("viendo-holobasura", "Viendo holobasura", 23,
            "Tres cristales verdes en la línea central que escupen la tele del mundo de antes. Enciéndelos con Técnica y no sueltes el mando.",
            "Cada Turno, por cristal encendido que controles: 1 en los Turnos 1 y 2, 2 en el 3 y 4 y 3 en el 5 y 6.", 1),
        new("los-ultimos-frutos-del-baden", "Los últimos frutos del Badén", 8,
            "El Doctor Sarious quiere la planta que pone burro a todo el Páramo, pero ni él sabe cuál es. Tres matojos en la línea central: muerde, tira 1d10 y reza por no palmar envenenado antes de dar con la buena.",
            "5 por cada planta buena que lleve tu peña al acabar. Una por cabeza, glotón.", null,
            Punkachopo2026),
        new("parasitos", "Parásitos", 9,
            "Tres mordedores tiesos con un gusano en el bulbo que los maneja como marionetas. Arrímate a los cadáveres, pero como te entre uno por la oreja, tu mini baila para el rival.",
            "2 por cada cadáver que controles al final de cada Turno.", null,
            Punkachopo2026),
        new("menudo-monton-de-mierda", "Menudo montón de mierda", 10,
            "El doctor quiere muestras de zurullo de bestia y te toca hurgar sin guantes. Tú eliges cuánto meter la mano, de 1 a 5 puntos, y tiras 1d6: si sale igual o menos, premio asqueroso y tirada de Dureza.",
            "Lo que hayas elegido por cada montón hurgado con éxito. Cada montón, una vez por Turno.", null,
            Punkachopo2026),
        new("punkalabazas", "El retorno de las Punkalabazas asesinas", 1,
            "Unos granjeros de Puentechatarra abonaron el huerto con un bidón de «complejo vitamínico» y ahora las calabazas muerden. Dos Punkalabazas se pasean a su bola, escupen pinchos y te atrapan con raíces: trinca una y que no se te escape, que la élite las paga a precio de oro.",
            "4 por cada Punkalabaza que tenga tu peña al acabar; 6 si quien la lleva está en tu zona de despliegue.", 2,
            Punkalabazas, HasArt: false),
        new("el-craabnaval", "El Craabnaval", 2,
            "Si no vas disfrazado de pirata craabiano no te dejan ni enterrar la sardina. Cinco cofres en cuadrado: ábrelos, tira 1d10 y cárgate con lo que salga, que puede ser un sombrero chulo, un parche que te deja cegato o una carga de profundidad en toda la boca.",
            "1 por complemento que lleve tu peña al acabar, 1 más por cada pollo con polea y 1 por cada complemento distinto, hasta 4.", 2,
            FreakWars2026, HasMap: false, Campaign: SardineCampaign, CampaignStep: 1),
        new("la-comitiva-funesta", "La comitiva funesta", 3,
            "Dos ataúdes por banda con un pez dentro y hasta cuatro porteadores cada uno. Pasea el muerto hasta el despliegue rival y entiérralo, mientras dos Viudas Lloronas vigilan que vayas bien disfrazado.",
            "5 por ataúd enterrado, −2 por ataúd que se quede sin enterrar en tu lado y 1 por cada pala que pilles.", 0,
            FreakWars2026, HasMap: false, Campaign: SardineCampaign, CampaignStep: 2),
        new("el-des-entierro-de-la-sardina", "El des-entierro de la sardina", 1,
            "Nueve montones de ceniza donde los guiris enterraron sus sardinas de casquillos. Gasta Acciones en escarbar, tira 1d10 y ayúdate con las palas, pero ojo, que alguna carga de no profundidad te revienta en la jeta.",
            "3 por sardina, 1 a 3 por martinejo y 1 por pollo con polea que lleve tu peña al acabar.", 2,
            FreakWars2026, HasMap: false, Campaign: SardineCampaign, CampaignStep: 3),
        new("a-la-caza-del-marrano-mecanico", "A la caza del marrano mecánico", 6,
            "Cochinillo, un cerdo de tuberías con motor de cortacésped que tira de aceite de freír, se ha escapado y va dando tumbos por el centro. Échale el cable de remolque con Técnica o Fuerza y arrástralo a tu lado antes de que te lo suelte el rival.",
            "1 cada vez que una mini tuya se haga con el marrano y 3 si lo tienes al acabar.", 2,
            Punkomunidad, HasMap: false, Author: "Frayleon"),
        new("a-que-te-mato", "A que te mato", 7,
            "Al jefe se le ha antojado Der Polliter, un pollo pendenciero que se mide el lomo con cualquiera. Zúrrale hasta tumbarlo, arrástralo del pescuezo a casa y, de paso, vigila las cuatro posiciones alrededor del centro.",
            "1 por posición vigilada cada Turno; al final, 5 si tienes al Pollito y 3 más si está en tu despliegue.", 2,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("al-rico-chisporrotazo", "Al rico chisporrotazo", 8,
            "Tres torretas de alta tensión que todavía escupen rayos al empezar cada ronda. Pégate a la base, hackea el panel con Técnica o Fuerza y llévate la pieza antes de acabar frito.",
            "1 por pieza saqueada que conserves al acabar y 2 más si está en tu despliegue. El PDF también da puntos por bañarse, a saber por qué.", 2,
            Punkomunidad, HasMap: false, Author: "Frayleon"),
        new("asalto-al-furgon-del-colacao", "Asalto al furgón del Colacao", 9,
            "La Banda de Zed sube una cuesta con un furgón cargado de Cola-Cao y Carlos, el chatarrero que conduce, no para de calarlo. Súbete al remolque en marcha con Agilidad, trinca una caja y que no te atropelle la tartana.",
            "3 por caja que saques del furgón, 1 por cada una rapiñada y −1 por cada mini tuya atropellada.", 2,
            Punkomunidad, Author: "Alex Rata, Flautaman, Álvaro Unami y Miguelo", Pages: 2),
        new("barrio-sesico", "Barrio Sésico", 11,
            "Llega una tormenta corrosiva y alguien ha perdido la imagen de don Teleñusco. Registra las cuatro casas de la placita con Técnica y sácalo en procesión antes de que la lluvia, que avanza desde los bordes, te deshaga.",
            "1 por encontrarlo; cada Turno, 2 si lo llevas en procesión y 1 por cada 10 cm que lo pasees.", 2,
            Punkomunidad, Author: "Miguelo & Flautaman"),
        new("barritas-energeticas", "Barritas energéticas", 12,
            "Tres de tus minis llevan en secreto una barrita de uraño empobrecido que se paga a buenas balas. Crúzalas hasta el despliegue rival sin que el otro se pispe de quién las lleva.",
            "Al acabar, 1 por mini con barrita y 3 si está en el despliegue rival. Salir por el borde del fondo rival también da 3, y esos ya no te los quita nadie.", 4,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("carino-he-mutado-a-los-ninos", "Cariño, he mutado a los niños", 13,
            "Escenario acuático: el chatarrero Guaytrapa ha mutado a sus críos con agua contaminada y hay que sacarlos antes de que llegue la parienta. Bucea en las zonas hondas con Dureza para pillar mutaciones; si fallas, la porquería del agua te tumba.",
            "3 por niño llevado a tierra firme y 1 por cada mutación que pillen tus minis.", 2,
            Punkomunidad, Author: "Miguelo & Keko"),
        new("cazafantasmones", "Cazafantasmones", 14,
            "Ocho fantasmones macarras revolotean por el centro. Pégate a uno y tira 1d10 con tu mochila de protones: puede que lo atrapes, que te posea o que te reviente en la espalda.",
            "1 por fantasmón que tengas al acabar, 2 si era de los gordos.", 2,
            Punkomunidad, HasMap: false, Author: "delKampo"),
        new("chaman-fermin", "Chamán Fermín", 15,
            "Tradición Unami: un recorrido en el centro con tres pisoteadores sueltos. Métete, cítalos y pasa Agilidad para recortar o Fuerza para cogerlos por los cuernos. Si fallas, cornada y al suelo.",
            "1 por mini bendecida que siga en pie al acabar; 5 más si hay masacre.", 2,
            Punkomunidad, Author: "Pavo & Polliter"),
        new("chiqui-una-cerveza", "Chiqui, una cerveza", 16,
            "Un calor del demonio y dos parguelas del V Reich paseando cerveza Miau por el centro. Pídeles una: pierdes una Acción para toda la partida y cuesta más darte, pero vas como un piojo.",
            "Al acabar, 1 por mini borracha que siga viva, 2 si se ha tomado dos.", 2,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("cometas-energeticas", "Cometas energéticas", 17,
            "Dos de tus minis, una la elige el rival, solo pueden volar cometas con hilo metálico en plena tormenta eléctrica. Plántalas en la franja central y aguanta, que cada Turno un rayo puede dejarlas hechas hollín.",
            "Cada Turno, por cometa viva en la franja central, tantos puntos como el número del Turno.", 4,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("como-alma-que-lleva-el-diablo", "Como alma que lleva el diablo", 18,
            "Carrera por el barrio más chungo de Puentechatarra, de dos a cinco bandas y sin despliegue. Corre y solo corre, que cualquier otra cosa te gana un tiro desde las ventanas, y en la meta trágate el fresisuis de la Manola sin palmar.",
            "Sin puntos ni Turnos fijos: gana la primera mini que llegue a la meta y supere Dureza ×2 al beberse el fresisuis.", 2,
            Punkomunidad, Author: "Miguelo, Caronte y Álvaro Unami", Pages: 2),
        new("cria-pavos-y-me-cagontusmuertos", "Cría pavos y me cagontusmuertos", 20,
            "Cuatro pavos parameños vuelan a su bola cagando ácido sobre quien pillan, y hay tres nidos en la línea central. Roba huevos para la tortilla, que los pavos acuden a defender a su prole.",
            "1 por huevo que conserve tu banda al acabar; como mucho 2 por mini.", 2,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("demasiado-mutante-para-amar", "Demasiado mutante para amar", 21,
            "Mutante Sue tiene 25 tacos, nadie la ha besado nunca y esta noche va a morrearse con todo lo que se mueva. Dos veces por Turno se pasea y elige víctima: o aceptas el beso y te quedas de piedra, o te resistes y sales tocado del todo.",
            "Al acabar, 2 por cada mini tuya que aceptó el beso y 1 por cada una que se resistió.", 2,
            Punkomunidad, HasMap: false, Author: "Miguelo & Keko"),
        new("el-almacen-olvidado", "El almacén olvidado", 22,
            "Un almacén de antes del Ciclón con raciones intactas, rodeado de tuberías que escupen gas. Fuerza la puerta con Técnica o Fuerza y aguanta dentro, donde solo vale el cuerpo a cuerpo a pelo, sin armas ni modificadores.",
            "1 por cada mini tuya viva dentro del almacén al final de cada ronda.", 0,
            Punkomunidad, HasMap: false, Author: "delKampo"),
        new("el-chatarrero-perdido", "El chatarrero perdido", 23,
            "Un chatarrero que sabe dónde hay un búnker militar está atado en el centro, en plena zona irradiada. Suéltalo con una Acción completa y tu dosis de suero, y cárgalo a cuestas, que no da un paso por sí mismo.",
            "Sacarlo por tu borde de despliegue, 5; por el del rival, 7. Si nadie lo saca: 3 a quien lo cargue al acabar o 2 a quien tenga más minis junto a él si está en el suelo.", 2,
            Punkomunidad, HasMap: false, Author: "Frayleon"),
        new("el-gusano-ano", "El gusano Ano", 24,
            "Bajo tierra vive un gusano que segrega lodo alucinógeno y abre agujeros al moverse. Métete en uno a por fango, pero al Turno siguiente el bicho se tira un pedo y te manda volando a 20 cm.",
            "3 al final de cada Turno si tienes algún vicioso en un agujero y 1 por cada mini abatida en combate.", 2,
            Punkomunidad, Author: "Miguelo & Keko"),
        new("el-hacha-de-la-paz", "El hacha de la paz", 25,
            "Cada banda lleva un tomahawk ceremonial que coge fuerza con cada baja. Revienta rivales con él y, desde el Turno 3, entiérralo lejos de tu borde; si el rival lo desentierra, te come la deshonra.",
            "1 por baja con el tomahawk; enterrarlo, 3, o 5 en el despliegue rival; masacre, 5; deshonrado, −5.", 2,
            Punkomunidad, HasMap: false, Author: "Álex Rata"),
        new("el-libro-de-las-pesadillas", "El libro de las pesadillas", 26,
            "Halloween en una mansión gótica de peli de miedo: tres montones de páginas de un libro que controla los sueños. Cada hoja que pillas te trae a un Psyco Killer por la espalda, y desde el Turno 3 solo se mata cuerpo a cuerpo.",
            "Gana quien acabe con más hojas en minis vivas.", 0,
            Punkomunidad, HasMap: false, Author: "delKampo"),
        new("el-ultimo-concierto", "El último concierto", 27,
            "El autobús blindado de una banda de punk de antes del fin, cargado de vinilos. Desvalíjalo con Técnica o Fuerza mientras la megafonía pega acoples cada vez más bestias, y lárgate antes de que el generador reviente en la ronda 6.",
            "1 por caja de vinilos que conserves al acabar.", 2,
            Punkomunidad, HasMap: false, Author: "Frayleon"),
        new("farmeo-de-aura-en-el-paramo", "Farmeo de aura en el Páramo", 28,
            "Lo que se lleva en el Páramo es plantarse delante del rival y marcarse un bailecito faltón. Se dispara como un ataque a distancia a 5 cm y, si el ofendido te devuelve la faltada, puntúa más todavía.",
            "1 por bailecito que impacte y 3 si abate. Devolver la faltada da 2 o 4.", 2,
            Punkomunidad, HasMap: false, Author: "delKampo"),
        new("fuegos-artifecales", "Fuegos artifecales", 29,
            "Cinco cajas misteriosas del país del hombre naranja. Ábrelas y tira 1d10: pueden reventarte en la cara, quemarte o soltar unos fuegos que dejan a todo dios embobado. Con suerte, hasta una bala.",
            "1 por cada fuego artifecal que lances, vivas o no para contarlo.", 2,
            Punkomunidad, Author: "Pavo & Polliter"),
        new("furbol", "Furbol", 30,
            "Partido en el Páramo con un galligarto, un martinejo y un punkicornio de balones. Cada Turno el público tira bombas y bichos, el entrenador echa una mano y el árbitro reparte piedrarjetas a quien saque un arma.",
            "Gana quien meta más goles. Si empatáis, cada baja rival es 1 punto.", 2,
            Punkomunidad, HasMap: false, Author: "Keko", Pages: 2),
        new("huelete-las-manos", "Huélete las manos", 32,
            "Fiestas en Fuerte Thule y toca cazar dos puercos bipolares para el codillo. Pilla uno y a cara o cruz: lo atrapas, te embiste o sale pitando soltando gases que dejan frito a quien los cruce.",
            "5 por cerdo en tu poder al acabar y 1 cada vez que lo capturas y te hueles las manos.", 4,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("la-cabana-del-tio-pum", "La cabaña del Tío Pum", 33,
            "DJ Mongo y Neumococo graban su podcast en la cabaña del Tío Pum, rodeada de doce trampas. Cruza los dos cinturones sin palmar y consigue el autógrafo a fuego en el pecho.",
            "3 por mini con autógrafo al acabar y 1 por cada mini rival con autógrafo que abatas.", 2,
            Punkomunidad, Author: "Miguelo, Keko & Hauclir"),
        new("la-casa-del-terror", "La casa del terror", 34,
            "Un pirado fan del gore os ha encerrado en su mansión con un collar eléctrico al cuello. Abre los cuatro cofres con Técnica o Fuerza: dentro hay llaves o trampas de cuerda, pinchos y sierra.",
            "Gana quien acabe con más llaves.", 2,
            Punkomunidad, HasMap: false, Author: "delKampo"),
        new("la-fosa", "La Fosa", 35,
            "Un agujero en el centro que, según dicen, da fuerza a quien lo alimenta con cadáveres. Quien caiga cerca del borde se precipita dentro, y salir cuesta dos tiradas seguidas.",
            "2 por cada mini rival dentro de la Fosa y 1 por cada muerto tuyo que tiren tus colegas. 3 si acabas con dos minis vivas al borde.", 0,
            Punkomunidad, HasMap: false, Author: "Frayleon"),
        new("la-herencia-de-tia-brandine", "La herencia de Tía Brandine", 36,
            "La Tía Brandine la ha palmado y toca repartirse las migajas a hostias al grito de «zorrigueya el último». La mesa se parte en cuatro cuadrantes y un círculo central: llena cada zona con más minis que el rival.",
            "Al acabar, 2 por cada zona donde tengas más minis que el rival. Empate, nadie la cobra.", 4,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("la-jungla-del-gasoil", "La jungla del gasoil", 37,
            "Bajo una gasolinera en ruinas crece un manglar de árboles que sudan gasoil y bidones con más fugas que un abuelo. Cárgate los barriles a la espalda, ordeña el árbol gasolinero y reza para que nada explote.",
            "Cada Turno, 1 por mini con barril; 2 por barril ordeñado del árbol y 3 por cada uno que llegue a tu despliegue.", 2,
            Punkomunidad, Author: "Miguelo"),
        new("la-punky-de-rojo", "La Punky de Rojo", 38,
            "La Punky de Rojo se ha quedado sin entrada para el concierto de «Mierda pa ti» y va a quitarle la suya a todo dios con una motosierra. Es indestructible, la controla quien tenga más minis cerca y a partir del Turno 2 pueden venir sus amigas.",
            "Pierde quien se haya dejado más entradas. Si empatáis, cada baja rival es 1 punto.", 2,
            Punkomunidad, HasMap: false, Author: "Miguelo y Álvaro Unami"),
        new("la-sombra-de-la-raptura", "La sombra de la raptura", 39,
            "Prueba de valor Unami: robar huevos de dos nidos de raptura. Si la cagas al cogerlo o lo aprietas demasiado, mamá raptura baja en picado y te estampa contra el suelo.",
            "1 por huevo y 3 por cada raptura bebé que salga al final; masacre, 5.", 2,
            Punkomunidad, Author: "Álex Rata"),
        new("la-taberna-de-nepe", "La taberna de Nepe", 40,
            "Nepe, un mutardo bicéfalo, lanza sus flambeados al aire en su tugurio de Puentechatarra. Caza uno al vuelo, bébetelo, que te trastoca los atributos, y luego luce tus pruebas chorras en las cuatro mesas del bar.",
            "1 por cada prueba superada en las mesas, al final de cada Turno.", 0,
            Punkomunidad, Author: "Miguelo, Keko & Flautaman", Pages: 2),
        new("las-puertas-del-tio-rick", "Las puertas del tío Rick", 42,
            "Seis portales interdimensionales de brilli brilli en mitad del Páramo. Cruza uno y tira 1d6: puedes salir por otro, salir en pelotas sin equipo, salir más tocho o perderte para siempre.",
            "1 por cada mini que salga bien por otro portal. Ninguna puede repetir portal.", 2,
            Punkomunidad, HasMap: false, Author: "delKampo"),
        new("lluvia-de-drones", "Lluvia de drones", 43,
            "Tres montones de drones estrellados con discos de datos que llevan a un búnker y cuenta atrás de autodestrucción. Saca un disco, que pesa y te frena, y pásalo en relevos hasta salir de la mesa antes de que todo pete.",
            "Cada disco sacado por tu borde, 4; por el del rival, 5. Si nadie saca ninguno, 1 por disco recuperado y 1 por mini rival abatida.", 2,
            Punkomunidad, HasMap: false, Author: "Frayleon"),
        new("los-cuatro-jinetes-del-paramo", "Los cuatro jinetes del Páramo", 44,
            "Cuatro moteros de «Dinamita pa los Pollos» cortan manos a machetazos para que Billy Joe vuelva a tocar el banjo. Mientras, rescata a tu TQM, que está en el despliegue rival, y tráelo de vuelta a tu mitad.",
            "Cada Turno, 5 si tienes a tu TQM rescatado y 5 más si está en tu mitad. Además, 3 por baja rival, 2 por mini en el despliegue rival y −1 por mano cortada.", 0,
            Punkomunidad, Author: "Miguelo & Alex Rata"),
        new("majauchsuwi-awakens", "Majauchsuwi Awakens", 45,
            "El pulpo gigante que adoran los Unami se va a despertar y te controlará la mente. Plántate en uno de los tres escudos mentales del centro antes de que abra el ojo, o acabarás currando para el rival.",
            "2 por escudo controlado al final de cada Turno y 1 por cada mini controlada por Majauchsuwi que muera; masacre, 5.", 2,
            Punkomunidad, Author: "Álex Rata", Pages: 2),
        new("mata-mutila-quema", "Mata, mutila, quema", 47,
            "Final de la guerra por La Gran Raja: sin objetivos ni tonterías, solo sangre para La Madre. Se juega obligatoriamente a 400 puntos y gana el más bruto.",
            "1 por cada 25 puntos de minis rivales abatidas, según su coste en la lista; masacre, 5.", 2,
            Punkomunidad, HasMap: false, Author: "Alex Rata"),
        new("ninos-dos-horas-de-digestion", "Niños, dos horas de digestión", 48,
            "La gran ola fecal sube desde los despliegues cada Turno y acaba anegando toda la mesa. Súbete a una de las tres tablas de wirfisú del centro, que solo caben dos, y que el rival se ahogue en la mierda.",
            "Al acabar, 3 por mini subida a una tabla y 1 por cada rival que abatas tú y no la ola.", 2,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("no-siento-las-piernas", "No siento las piernas", 49,
            "Dos bandas a tortas se han colado en el territorio de Pum Spencer. Cada 1 o 10 natural que salga en cualquier tirada trae a sus esbirros, que cargan contra lo que pillen.",
            "2 por baja de la banda rival, 1 por esbirro de Pum Spencer abatido y 1 por cada mini tuya que sobreviva a un esbirro.", 2,
            Punkomunidad, HasMap: false, Author: "Miguelo"),
        new("protege-tu-mierda", "Protege tu mierda", 50,
            "Cada banda tiene su montón de mierda con 20 trastos y nada les pone más que robar del ajeno. Afana objetos con Técnica o Fuerza, súmalos a tu montón y defiende el tuyo a muerte.",
            "Gana quien acabe con el montón más entero; 3 más a quien tenga más minis junto al montón rival.", 2,
            Punkomunidad, Author: "delKampo"),
        new("retrete-al-futuro", "Retrete al futuro", 51,
            "Tres retretes de obra que abren un vórtice temporal cuando plantas un pino dentro, vigilados por dos chupacabras del V Reich. Cada mini solo tiene una caca por partida, así que úsala bien.",
            "2 por cada retrete usado al final de cada Turno y, al acabar, 1 por mini rival abatida.", 2,
            Punkomunidad, Author: "Miguelo, Keko & Flautaman"),
        new("salvad-la-punkanavidad", "Salvad la Punkanavidad", 52,
            "Santabot, un robot asesino con un cañón de caramelos, guarda su alijo de regalos robados en el centro. Afánale uno sin que te tumbe a polvorones, y ojo, que algún paquetito revienta con un «jo, jo, jo».",
            "1 por regalo que tenga tu banda al acabar. Uno por mini.", 2,
            Punkomunidad, HasMap: false, Author: "Pavo & Polliter"),
        new("semana-santa-en-julio", "Semana Santa, ¿en julio?", 53,
            "Nueve marcadores alrededor de un avión estrellado y en uno está la reliquia del hombre naranja. Busca con 1d10 hasta que salga el 7 y luego arrímate para que te bendiga.",
            "1 por mini bendecida que siga viva al acabar; 5 más si hay masacre.", 2,
            Punkomunidad, Author: "Pavo & Polliter"),
        new("semillas-espaciales", "Semillas espaciales", 54,
            "Han aterrizado unos bichos de otro planeta en Puentechatarra: Chuchulo, el jefe, y seis semillas que escupen plasma a todo lo que se acerca. Revienta semillas sin parar, que mientras Chuchulo viva siempre vuelven a ser seis.",
            "1 por semilla abatida y 1 por cada cadáver suyo que rapiñes y conserves; 5 más si cae Chuchulo.", 2,
            Punkomunidad, HasMap: false, Author: "delKampo"),
        new("sus-huevos-gordos", "Sus huevos gordos", 55,
            "Toca robar huevos del nido del Cabronosaurio antes de que eclosionen. Tira 1d6 al meter la mano, que puede morderte el bebé, y huye de mamá, que pega como un camión.",
            "1 por huevo que conserves al acabar y 3 si abates al Cabronosaurio.", 2,
            Punkomunidad, HasMap: false, Author: "delKampo"),
        new("ya-tocaba-bano", "Ya tocaba baño", 56,
            "Cuatro tinas mugrientas para quitarse la roña de olvifante muerto, y nadie respeta la cola. Métete en una, sal más fuerte y parte la cara al que te pille en pelotas dentro del agua.",
            "2 por cada baño y 1 por cada rival que abatas mientras se baña.", 2,
            Punkomunidad, Author: "delKampo"),
        new("birra-helada", "Birra helada", 59,
            "Sajarratas se dejó tirada en mitad del Páramo una nevera industrial llena de birras frías. Revienta el cierre con Técnica o Fuerza, y desde el Turno 3 ponte a cubierto, que el sol de justicia te fríe. En la minicampaña todo lo que pilles o sufras se arrastra a las siguientes.",
            "2 por cada saqueo con éxito a la nevera; 3 a quien tenga más minis en pie a 15 cm de ella al acabar.", 2,
            Punkomunidad, HasMap: false, Author: "Keko y Miguelo", Campaign: SummerCampaign, CampaignStep: 1),
        new("el-camion-de-los-polos-de-uranio", "El camión de los polos de uranio", 60,
            "Luis Frigo ha plantado tres carritos de polos de uranio en la línea central. Chupa uno y te sube la Fuerza y la Agilidad ese Turno, pero ojo con la congelación cerebral radiactiva.",
            "2 por carrito que controles o hayas saqueado al final de cada Turno y 2 más por baja rival en el Turno en que te comes un polo.", 2,
            Punkomunidad, HasMap: false, Author: "Keko y Miguelo", Campaign: SummerCampaign, CampaignStep: 2),
        new("guirismog-y-la-piscina-radiactiva", "Guirismog y la piscina radiactiva", 61,
            "Una piscina fosforito en un antiguo complejo vacacional y medio Páramo a hostias por ella. Te quita los males de las misiones anteriores si pasas dentro toda la activación, aunque resbala y alguna vez te pega un chute de radiación.",
            "1 por Turno que controles la piscina; 2 más si tu líder o tu mini más cara acaba en remojo.", 0,
            Punkomunidad, HasMap: false, Author: "Keko y Miguelo", Campaign: SummerCampaign, CampaignStep: 3),
        new("el-dia-que-me-cago-en-todos-tus-muertos", "El día que me cago en todos tus muertos", 63,
            "Toca honrar a los muertos, que en el Páramo es darse de hostias y profanar las tumbas del rival a gapos, grafitis y bolas de barro. Cada banda pone cuatro tumbas y se desecran con Técnica en la mitad del rival.",
            "1 por cada desecración, salga bien o mal; si fallas, esa tumba ya no da más.", 0,
            Punkomunidad, Author: "Barón", Campaign: DeadCampaign, CampaignStep: 1),
        new("la-carabasera", "La Carabasera", 64,
            "Una mutarda con la cabeza hinchada como una calabaza pasea por Puentechatarra y la única cura es reventársela a palos. Atízale con Fuerza para que suelte carabasas y róbaselas al rival en los asaltos.",
            "1 por carabasa en tu mitad que no tenga el rival y 1d3 más por cada mini tuya que sujete una.", 0,
            Punkomunidad, HasMap: false, Author: "Barón", Campaign: DeadCampaign, CampaignStep: 2),
        new("la-rave-de-todos-tus-muertos", "La rave de todos tus muertos", 65,
            "Rave con pogo y orquesta verbenera en la noche de los muertos. Cada uno elige una mini del rival como estrella de la verbena; súbete al escenario, menéate en la pista o rompe el equipo de sonido como un buen aguafiestas.",
            "Cada Turno, 2 por mini en el escenario, 1 en la pista, 2 por la mesa de mezclas y 1 por pieza de equipo rota. Si se rompe todo, solo cuenta lo roto.", 0,
            Punkomunidad, Author: "Barón", Campaign: DeadCampaign, CampaignStep: 3),
    ];

    private static readonly Dictionary<string, Mission> ById = All.ToDictionary(m => m.Id, StringComparer.Ordinal);

    public static Mission? Find(string? id) => id is not null && ById.TryGetValue(id, out var mission) ? mission : null;

    /// <summary>Minicampaña veraniega del Páramo (Punkomunidad).</summary>
    public const string SummerCampaign = "Minicampaña veraniega del Páramo";

    /// <summary>Minicampaña El día de todos tus muertos (Punkomunidad).</summary>
    public const string DeadCampaign = "Minicampaña El día de todos tus muertos";

    /// <summary>Minicampaña El entierro de la sardina (Freak Wars 2026).</summary>
    public const string SardineCampaign = "Minicampaña El entierro de la sardina";

    /// <summary>"Minicampaña … · 2 de 3", o null si la misión no es de ninguna.</summary>
    public static string? CampaignLabel(Mission mission) =>
        mission is { Campaign: { } campaign, CampaignStep: { } step }
            ? $"{campaign} · {step} de {All.Count(m => m.Campaign == campaign)}"
            : null;

    /// <summary>Si la misión entra en ese grupo.</summary>
    public static bool InPool(Mission mission, MissionPool pool) => pool switch
    {
        MissionPool.Official => !mission.IsCommunity,
        MissionPool.Community => mission.IsCommunity,
        _ => true,
    };

    /// <summary>Misión al azar del grupo elegido. Si se pasa la actual, nunca repite esa.</summary>
    public static Mission Random(Random random, string? exceptId = null, MissionPool pool = MissionPool.All)
    {
        var candidates = All.Where(m => m.Id != exceptId && InPool(m, pool)).ToList();
        return candidates[random.Next(candidates.Count)];
    }

    /// <summary>Enlace al PDF abierto por la página de la misión; null si su PDF no está en la web.</summary>
    public static string? PdfLink(Mission mission) =>
        (mission.Source is null ? PdfUrl : mission.Source.Pdf) is { } pdf ? $"{pdf}#page={mission.Page}" : null;

    /// <summary>Nombre del documento del que sale: "Escenarios" o el de su publicación con el año.</summary>
    public static string DocumentName(Mission mission) =>
        mission.Source is { } source ? $"{source.Name} {source.Year}" : "Escenarios";

    /// <summary>"p. 5" o "pp. 17-18" si ocupa más de una.</summary>
    public static string PageLabel(Mission mission) =>
        mission.Pages > 1 ? $"pp. {mission.Page}-{mission.Page + mission.Pages - 1}" : $"p. {mission.Page}";
}
