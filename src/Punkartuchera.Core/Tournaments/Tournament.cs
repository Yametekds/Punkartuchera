using System.Text.Json.Serialization;

namespace Punkartuchera.Core.Tournaments;

/// <summary>
/// Un torneo por sistema suizo que lleva el móvil del organizador. Puede ir en línea: los jugadores
/// entran con un código, ven el torneo al momento y mandan el resultado de su mesa. Sin red, el organizador
/// recoge los resultados escaneando el QR de cada mesa o apuntándolos a mano.
/// </summary>
public sealed class Tournament
{
    public const int MinPlayers = 2;
    public const int MaxPlayers = 128;
    public const int MaxNameLength = 60;
    public const int MaxRounds = 12;

    /// <summary>Tope de los puntos de una partida.</summary>
    public const int MaxScore = 999;

    /// <summary>Puntos de torneo por ganar, empatar y perder. El descanso cuenta como victoria.</summary>
    public const int WinPoints = 3;
    public const int DrawPoints = 1;
    public const int LossPoints = 0;

    /// <summary>Tope de Puntos de victoria por partida que recomienda el POTS (entre 15 y 20).</summary>
    public const int DefaultScoreCap = 20;
    public const int MinScoreCap = 10;
    public const int MaxScoreCap = 50;

    /// <summary>Puntos de victoria extra para quien Abate a toda la banda rival (Arrasamiento del POTS).</summary>
    public const int WipeoutBonus = 5;

    /// <summary>Tope de los Puntos de Escenario de una partida.</summary>
    public const int MaxScenarioPoints = 99;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public List<TournamentPlayer> Players { get; set; } = [];

    public List<TournamentRound> Rounds { get; set; } = [];

    /// <summary>Rondas previstas. Se puede acabar antes o añadir alguna más.</summary>
    public int PlannedRounds { get; set; }

    /// <summary>Semilla del sorteo de la primera ronda, para poder enseñar que fue al azar.</summary>
    public uint Seed { get; set; }

    public bool Finished { get; set; }

    /// <summary>
    /// Tope de Puntos de victoria por partida para la clasificación. Sin valor no hay tope
    /// (torneos guardados antes de que existiera).
    /// </summary>
    public int? ScoreCap { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Jugador que es la propia organización, si además de dirigir juega con una banda de su móvil.</summary>
    public Guid? HostPlayerId { get; set; }

    /// <summary>Enlace con el relé si el torneo va en línea. En los móviles de los jugadores, su copia de solo lectura.</summary>
    public TournamentLink? Online { get; set; }

    /// <summary>Sin rondas todavía: la inscripción sigue abierta.</summary>
    [JsonIgnore]
    public bool Started => Rounds.Count > 0;

    /// <summary>Copia de un jugador: la lleva otro móvil y aquí solo se ve.</summary>
    [JsonIgnore]
    public bool IsGuestCopy => Online is { IsHost: false };

    [JsonIgnore]
    public TournamentRound? CurrentRound => Rounds.Count > 0 ? Rounds[^1] : null;

    [JsonIgnore]
    public TournamentPlayer? HostPlayer => HostPlayerId is { } id ? FindPlayer(id) : null;

    public TournamentPlayer? FindPlayer(Guid playerId) => Players.FirstOrDefault(p => p.Id == playerId);

    /// <summary>Rondas recomendadas para que salga un ganador claro: log2 del número de jugadores, redondeado hacia arriba.</summary>
    public static int RecommendedRounds(int players) =>
        players < 2 ? 1 : Math.Min(MaxRounds, (int)Math.Ceiling(Math.Log2(players)));

    /// <summary>
    /// Puntos de victoria de una partida tal como cuentan para la clasificación. Cada bando se queda
    /// como mucho con el tope; si los dos lo pasan, el ganador se lleva el tope más uno y el perdedor el tope.
    /// </summary>
    public static (int A, int B) CappedScores(TournamentResult result, int? cap)
    {
        if (cap is not { } max)
        {
            return (result.ScoreA, result.ScoreB);
        }

        if (result.ScoreA > max && result.ScoreB > max)
        {
            return result.Outcome switch
            {
                MatchOutcome.WinA => (max + 1, max),
                MatchOutcome.WinB => (max, max + 1),
                _ => (max, max),
            };
        }

        return (Math.Min(result.ScoreA, max), Math.Min(result.ScoreB, max));
    }
}

/// <summary>Un jugador del torneo con la banda que lleva.</summary>
public sealed class TournamentPlayer
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre del jugador. Sale del nickname con el que se pasó la banda, pero el organizador lo puede cambiar.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Banda en el móvil del organizador.</summary>
    public Guid BandId { get; set; }

    /// <summary>
    /// Identificador de la banda en el móvil de su dueño (en las rivales, su SourceId).
    /// Es lo que trae el QR de resultado de la mesa para saber de quién es cada marcador.
    /// </summary>
    public Guid BandOriginId { get; set; }

    public string BandName { get; set; } = string.Empty;

    public string FactionId { get; set; } = string.Empty;

    public int? BandCost { get; set; }

    /// <summary>Abandonó el torneo: no se le empareja más, pero sus partidas siguen contando.</summary>
    public bool Dropped { get; set; }
}

public sealed class TournamentRound
{
    public int Number { get; set; }

    public List<TournamentPairing> Pairings { get; set; } = [];

    [JsonIgnore]
    public bool Complete => Pairings.All(p => p.IsBye || p.Result is not null);
}

/// <summary>Una mesa de una ronda. Sin jugador B es un descanso (bye).</summary>
public sealed class TournamentPairing
{
    public int Table { get; set; }

    public Guid PlayerA { get; set; }

    public Guid? PlayerB { get; set; }

    public TournamentResult? Result { get; set; }

    [JsonIgnore]
    public bool IsBye => PlayerB is null;

    public bool Involves(Guid playerId) => PlayerA == playerId || PlayerB == playerId;

    public Guid? OpponentOf(Guid playerId) =>
        PlayerA == playerId ? PlayerB : PlayerB == playerId ? PlayerA : null;
}

public sealed class TournamentResult
{
    public MatchOutcome Outcome { get; set; }

    public int ScoreA { get; set; }

    public int ScoreB { get; set; }

    /// <summary>Puntos de Escenario (cartas de Escenario y extras del organizador). Son el primer desempate.</summary>
    public int ScenarioA { get; set; }

    public int ScenarioB { get; set; }

    /// <summary>A arrasó a B: ScoreA ya lleva sumados los <see cref="Tournament.WipeoutBonus"/> puntos.</summary>
    public bool WipeoutA { get; set; }

    /// <summary>B arrasó a A: ScoreB ya lleva sumados los <see cref="Tournament.WipeoutBonus"/> puntos.</summary>
    public bool WipeoutB { get; set; }

    /// <summary>Cómo llegó: escaneado de la mesa o apuntado a mano.</summary>
    public ResultSource Source { get; set; }

    public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum MatchOutcome
{
    WinA,
    WinB,
    Draw
}

public enum ResultSource
{
    Manual,
    Qr,

    /// <summary>Lo marcaron los dos jugadores de la mesa desde su móvil y coincidía.</summary>
    Players
}

/// <summary>
/// Lo que hace falta para llevar un torneo en línea. La llave solo sale de este móvil hacia el relé.
/// </summary>
public sealed class TournamentLink
{
    public string Code { get; set; } = string.Empty;

    /// <summary>Identificador de este móvil en el relé.</summary>
    public string RelayId { get; set; } = string.Empty;

    public string Token { get; set; } = string.Empty;

    public bool IsHost { get; set; }

    /// <summary>El código ya no vale: el organizador lo cerró, caducó o el jugador salió.</summary>
    public bool Closed { get; set; }

    /// <summary>Organizador: qué jugador del torneo es cada móvil conectado (identificador del relé → jugador).</summary>
    public Dictionary<string, Guid> Seats { get; set; } = [];

    /// <summary>Organizador: resultados que han marcado los jugadores y aún no se han apuntado.</summary>
    public List<TournamentReport> Reports { get; set; } = [];

    /// <summary>Jugador: la banda con la que se apuntó.</summary>
    public Guid? BandId { get; set; }

    /// <summary>Jugador: quién es en el torneo, cuando el organizador ya lo ha apuntado.</summary>
    public Guid? PlayerId { get; set; }

    /// <summary>
    /// Jugador: el organizador ya lo tuvo apuntado. Si deja de estarlo (ha entrado con la misma banda desde otro móvil),
    /// no lo vuelve a pedir con cada estado: solo al reconectar.
    /// </summary>
    public bool WasSeated { get; set; }

    /// <summary>Jugador: el resultado que ha marcado y que el organizador aún no ha apuntado.</summary>
    public TournamentReport? PendingReport { get; set; }

    /// <summary>Jugador: qué mesas de la ronda tienen resultado marcado y por quién, según el organizador.</summary>
    public List<TableReports> Tables { get; set; } = [];
}

/// <summary>El resultado de una mesa tal como lo marca uno de sus jugadores, en el orden de la mesa (A y B).</summary>
public sealed class TournamentReport
{
    public int Round { get; set; }

    public int Table { get; set; }

    /// <summary>Jugador que lo marca.</summary>
    public Guid PlayerId { get; set; }

    public MatchOutcome Outcome { get; set; }

    /// <summary>Puntos de victoria sin el Arrasamiento.</summary>
    public int ScoreA { get; set; }

    public int ScoreB { get; set; }

    public int ScenarioA { get; set; }

    public int ScenarioB { get; set; }

    public bool WipeoutA { get; set; }

    public bool WipeoutB { get; set; }

    [JsonIgnore]
    public ResultExtras Extras => new(ScenarioA, ScenarioB, WipeoutA, WipeoutB);

    /// <summary>Los dos han marcado lo mismo.</summary>
    public bool SameResult(TournamentReport other) =>
        Outcome == other.Outcome && ScoreA == other.ScoreA && ScoreB == other.ScoreB
        && ScenarioA == other.ScenarioA && ScenarioB == other.ScenarioB
        && WipeoutA == other.WipeoutA && WipeoutB == other.WipeoutB;
}

/// <summary>Quién ha marcado ya el resultado de una mesa y si no coincide.</summary>
public sealed class TableReports
{
    public int Round { get; set; }

    public int Table { get; set; }

    public List<Guid> By { get; set; } = [];

    public bool Conflict { get; set; }
}
