using System.Text.Json;
using System.Text.Json.Serialization;
using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.Core.Tournaments;

/// <summary>
/// Lo que se mandan el organizador y los jugadores de un torneo a través del relé. Todo lo que llega
/// se trata como dato no fiable y se valida aquí.
/// <list type="bullet">
/// <item><c>state</c> (organizador → jugadores): el torneo entero (<see cref="State"/>). El relé guarda el último
/// para dárselo a quien se conecte.</item>
/// <item><c>join</c> (jugador → organizador): la banda en formato QR y el nickname. Se repite al reconectar
/// hasta que el organizador lo tiene apuntado.</item>
/// <item><c>report</c> (jugador → organizador): el resultado de su mesa, en el orden de la mesa.</item>
/// <item><c>left</c> y <c>bye</c>: los manda el relé cuando un jugador sale o el organizador cierra.</item>
/// </list>
/// En lo que llega de un jugador, <see cref="From"/> lo pone el relé: nadie puede hacerse pasar por otro.
/// </summary>
public sealed class TournamentMessage
{
    /// <summary>La banda en formato QR ocupa como mucho 2400 caracteres; se deja margen.</summary>
    public const int MaxBandChars = 4000;

    public const int MaxRelayIdChars = 64;

    [JsonPropertyName("type")] public string Type { get; set; } = string.Empty;

    [JsonPropertyName("from")] public string? From { get; set; }

    [JsonPropertyName("band")] public string? Band { get; set; }

    [JsonPropertyName("name")] public string? Name { get; set; }

    [JsonPropertyName("round")] public int? Round { get; set; }

    [JsonPropertyName("table")] public int? Table { get; set; }

    [JsonPropertyName("outcome")] public MatchOutcome? Outcome { get; set; }

    [JsonPropertyName("a")] public int? ScoreA { get; set; }

    [JsonPropertyName("b")] public int? ScoreB { get; set; }

    [JsonPropertyName("pa")] public int? ScenarioA { get; set; }

    [JsonPropertyName("pb")] public int? ScenarioB { get; set; }

    [JsonPropertyName("wa")] public bool? WipeoutA { get; set; }

    [JsonPropertyName("wb")] public bool? WipeoutB { get; set; }

    [JsonPropertyName("t")] public TournamentSnapshot? State { get; set; }

    public static TournamentMessage Join(string band, string name) =>
        new() { Type = TournamentMessageTypes.Join, Band = band, Name = name };

    public static TournamentMessage Report(TournamentReport r) => new()
    {
        Type = TournamentMessageTypes.Report,
        Round = r.Round,
        Table = r.Table,
        Outcome = r.Outcome,
        ScoreA = r.ScoreA,
        ScoreB = r.ScoreB,
        ScenarioA = r.ScenarioA,
        ScenarioB = r.ScenarioB,
        WipeoutA = r.WipeoutA,
        WipeoutB = r.WipeoutB,
    };

    public static TournamentMessage StateOf(Tournament tournament) =>
        new() { Type = TournamentMessageTypes.State, State = TournamentSnapshot.From(tournament) };

    public string Serialize() => JsonSerializer.Serialize(this, TournamentMessageJsonContext.Default.TournamentMessage);

    /// <summary>El resultado que trae un <c>report</c>, ya validado.</summary>
    public TournamentReport ToReport(Guid playerId) => new()
    {
        Round = Round!.Value,
        Table = Table!.Value,
        PlayerId = playerId,
        Outcome = Outcome!.Value,
        ScoreA = ScoreA!.Value,
        ScoreB = ScoreB!.Value,
        ScenarioA = ScenarioA ?? 0,
        ScenarioB = ScenarioB ?? 0,
        WipeoutA = WipeoutA ?? false,
        WipeoutB = WipeoutB ?? false,
    };

    /// <summary>Lee y valida un mensaje. Devuelve false si no es uno que se sepa tratar.</summary>
    public static bool TryParse(string json, out TournamentMessage message)
    {
        message = new TournamentMessage();
        TournamentMessage? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize(json, TournamentMessageJsonContext.Default.TournamentMessage);
        }
        catch (JsonException)
        {
            return false;
        }

        if (parsed is null || parsed.From is { Length: > MaxRelayIdChars })
        {
            return false;
        }

        var valid = parsed.Type switch
        {
            TournamentMessageTypes.State => parsed.State?.IsValid() == true,
            TournamentMessageTypes.Join => parsed.From is not null && parsed.Band is { Length: > 0 and <= MaxBandChars } && parsed.Name is null or { Length: <= 200 },
            TournamentMessageTypes.Report => parsed.From is not null && parsed.IsValidReport(),
            TournamentMessageTypes.Left => parsed.From is not null,
            TournamentMessageTypes.Bye => true,
            _ => false,
        };
        if (valid)
        {
            message = parsed;
        }

        return valid;
    }

    private bool IsValidReport() =>
        Round is >= 1 and <= Tournament.MaxRounds
        && Table is >= 1 and <= Tournament.MaxPlayers
        && Outcome is { } outcome && Enum.IsDefined(outcome)
        && ScoreA is >= 0 and <= Tournament.MaxScore
        && ScoreB is >= 0 and <= Tournament.MaxScore
        && ScenarioA is null or (>= 0 and <= Tournament.MaxScenarioPoints)
        && ScenarioB is null or (>= 0 and <= Tournament.MaxScenarioPoints)
        && !(WipeoutA == true && WipeoutB == true);
}

/// <summary>
/// El torneo tal como lo ven los jugadores: sin la llave del organizador, sin las bandas enteras
/// y sin los resultados marcados que no coinciden (solo quién ha marcado).
/// </summary>
public sealed class TournamentSnapshot
{
    [JsonPropertyName("n")] public string Name { get; set; } = string.Empty;

    [JsonPropertyName("p")] public List<SnapshotPlayer> Players { get; set; } = [];

    [JsonPropertyName("r")] public List<TournamentRound> Rounds { get; set; } = [];

    [JsonPropertyName("pr")] public int PlannedRounds { get; set; }

    [JsonPropertyName("f")] public bool Finished { get; set; }

    [JsonPropertyName("cap")] public int? ScoreCap { get; set; }

    [JsonPropertyName("seed")] public uint Seed { get; set; }

    /// <summary>Jugador que es la organización, si también juega.</summary>
    [JsonPropertyName("h")] public Guid? HostPlayerId { get; set; }

    /// <summary>Identificador de cada móvil en el relé y el jugador que es.</summary>
    [JsonPropertyName("seats")] public Dictionary<string, Guid> Seats { get; set; } = [];

    [JsonPropertyName("tables")] public List<TableReports> Tables { get; set; } = [];

    public static TournamentSnapshot From(Tournament t)
    {
        var round = t.CurrentRound?.Number ?? 0;
        var reports = t.Online?.Reports ?? [];
        return new TournamentSnapshot
        {
            Name = t.Name,
            Players = t.Players.Select(p => new SnapshotPlayer
            {
                Id = p.Id,
                Name = p.Name,
                BandName = p.BandName,
                FactionId = p.FactionId,
                BandCost = p.BandCost,
                Dropped = p.Dropped,
            }).ToList(),
            Rounds = t.Rounds,
            PlannedRounds = t.PlannedRounds,
            Finished = t.Finished,
            ScoreCap = t.ScoreCap,
            Seed = t.Seed,
            HostPlayerId = t.HostPlayerId,
            Seats = t.Online?.Seats ?? [],
            Tables = reports
                .Where(r => r.Round == round)
                .GroupBy(r => r.Table)
                .Select(g => new TableReports
                {
                    Round = round,
                    Table = g.Key,
                    By = g.Select(r => r.PlayerId).ToList(),
                    Conflict = g.Count() > 1 && !g.First().SameResult(g.Last()),
                })
                .ToList(),
        };
    }

    /// <summary>Pasa el estado a la copia del jugador, sin tocar su enlace con el relé.</summary>
    public void ApplyTo(Tournament copy)
    {
        copy.Name = Name;
        copy.Players = Players.Select(p => new TournamentPlayer
        {
            Id = p.Id,
            Name = p.Name,
            BandName = p.BandName,
            FactionId = p.FactionId,
            BandCost = p.BandCost,
            Dropped = p.Dropped,
        }).ToList();
        copy.Rounds = Rounds;
        copy.PlannedRounds = PlannedRounds;
        copy.Finished = Finished;
        copy.ScoreCap = ScoreCap;
        copy.Seed = Seed;
        copy.HostPlayerId = HostPlayerId;
        if (copy.Online is { } link)
        {
            link.PlayerId = Seats.TryGetValue(link.RelayId, out var me) ? me : null;
            link.WasSeated |= link.PlayerId is not null;
            link.Tables = Tables;
        }
    }

    /// <summary>Tamaños y referencias coherentes: lo que no lo sea no se enseña.</summary>
    public bool IsValid()
    {
        if (Name.Length > Tournament.MaxNameLength * 2
            || Players.Count > Tournament.MaxPlayers
            || Rounds.Count > Tournament.MaxRounds
            || PlannedRounds is < 0 or > Tournament.MaxRounds
            || Seats.Count > Tournament.MaxPlayers
            || Tables.Count > Tournament.MaxPlayers)
        {
            return false;
        }

        if (Players.Any(p => p.Name.Length > Tournament.MaxNameLength * 2 || p.BandName.Length > 200 || p.FactionId.Length > 64))
        {
            return false;
        }

        var ids = Players.Select(p => p.Id).ToHashSet();
        if (ids.Count != Players.Count || HostPlayerId is { } host && !ids.Contains(host))
        {
            return false;
        }

        foreach (var round in Rounds)
        {
            if (round.Pairings.Count > Tournament.MaxPlayers
                || round.Pairings.Any(p => !ids.Contains(p.PlayerA) || p.PlayerB is { } b && !ids.Contains(b)))
            {
                return false;
            }
        }

        return Seats.All(s => s.Key.Length <= TournamentMessage.MaxRelayIdChars && ids.Contains(s.Value))
            && Tables.All(t => t.By.Count <= 2);
    }
}

public sealed class SnapshotPlayer
{
    [JsonPropertyName("id")] public Guid Id { get; set; }

    [JsonPropertyName("n")] public string Name { get; set; } = string.Empty;

    [JsonPropertyName("b")] public string BandName { get; set; } = string.Empty;

    [JsonPropertyName("f")] public string FactionId { get; set; } = string.Empty;

    [JsonPropertyName("c")] public int? BandCost { get; set; }

    [JsonPropertyName("d")] public bool Dropped { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TournamentMessage))]
public sealed partial class TournamentMessageJsonContext : JsonSerializerContext;
