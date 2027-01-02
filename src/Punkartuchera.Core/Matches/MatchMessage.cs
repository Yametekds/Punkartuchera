using System.Text.Json;
using System.Text.Json.Serialization;
using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.Core.Matches;

/// <summary>
/// Lo que un móvil le manda al otro a través del relé. Todo lo que llega se trata como dato no fiable:
/// se valida aquí antes de tocar la partida.
/// <list type="bullet">
/// <item><c>hello</c>: la banda en formato QR, la ronda y el estado de cada miembro. Se manda al conectar;
/// con <see cref="Reply"/> pide al otro que conteste con el suyo.</item>
/// <item><c>status</c>: estado de cada miembro propio, en el orden de la banda enviada, más los puntos
/// del marcador y los contadores propios (dosis, cargas, reglas de un solo uso…).</item>
/// <item><c>round</c>: cambio de ronda o fin de la partida.</item>
/// <item><c>photo</c>: con <see cref="Need"/>, pide las fotos de esos miembros (índices de la banda enviada);
/// con <see cref="Index"/>, trae la foto de un miembro: la dirección de la oficial o la propia reducida, en base64.
/// En el <c>hello</c>, <see cref="Pictures"/> dice qué miembros tienen foto para que el otro pida las que le falten.</item>
/// <item><c>mission</c>: cambio de misión (<see cref="Mission"/>, vacía si se quita) con su reloj <see cref="MissionStamp"/>.
/// También va en el <c>hello</c>.</item>
/// <item><c>map</c>: cambio de mapa (<see cref="Map"/>, la consulta del generador, vacía si se quita) con su reloj
/// <see cref="MapStamp"/>. También va en el <c>hello</c>.</item>
/// <item><c>ready</c>: ronda a la que quiere pasar el jugador (<see cref="Ready"/>, vacía si cancela), con el reloj de la ronda
/// que tenía al pedirlo. También va en el <c>hello</c>.</item>
/// <item><c>bye</c>: lo manda el relé cuando el rival cierra la partida.</item>
/// </list>
/// </summary>
public sealed class MatchMessage
{
    public const int MaxMembers = 60;

    public const int MaxCounters = 200;

    public const int MaxCounterKey = 48;

    /// <summary>Largo máximo de la dirección de una foto oficial.</summary>
    public const int MaxUrlLength = 500;

    public const int MaxMissionId = 64;

    /// <summary>Foto reducida en base64: deja sitio en el mensaje para el resto de campos.</summary>
    public const int MaxImageChars = RelayProtocol.MaxMessageBytes - 512;

    [JsonPropertyName("type")] public string Type { get; set; } = string.Empty;

    [JsonPropertyName("band")] public string? Band { get; set; }

    [JsonPropertyName("reply")] public bool Reply { get; set; }

    [JsonPropertyName("round")] public int? Round { get; set; }

    [JsonPropertyName("stamp")] public long? Stamp { get; set; }

    [JsonPropertyName("over")] public bool? Over { get; set; }

    [JsonPropertyName("members")] public List<MemberFlags>? Members { get; set; }

    [JsonPropertyName("score")] public int? Score { get; set; }

    [JsonPropertyName("counters")] public Dictionary<string, int>? Counters { get; set; }

    /// <summary>En el <c>hello</c>: índices de los miembros propios que tienen foto oficial o propia.</summary>
    [JsonPropertyName("pics")] public List<int>? Pictures { get; set; }

    /// <summary>En un <c>photo</c>: índices de los miembros del otro cuyas fotos faltan.</summary>
    [JsonPropertyName("need")] public List<int>? Need { get; set; }

    /// <summary>En un <c>photo</c>: miembro al que pertenece la foto.</summary>
    [JsonPropertyName("i")] public int? Index { get; set; }

    /// <summary>Dirección de la foto oficial.</summary>
    [JsonPropertyName("url")] public string? Url { get; set; }

    /// <summary>Foto propia reducida, en base64.</summary>
    [JsonPropertyName("img")] public string? Image { get; set; }

    /// <summary>Tipo de <see cref="Image"/>: image/jpeg, image/png o image/webp.</summary>
    [JsonPropertyName("mime")] public string? Mime { get; set; }

    [JsonPropertyName("mission")] public string? Mission { get; set; }

    [JsonPropertyName("ms")] public long? MissionStamp { get; set; }

    [JsonPropertyName("ready")] public int? Ready { get; set; }

    [JsonPropertyName("map")] public string? Map { get; set; }

    [JsonPropertyName("mps")] public long? MapStamp { get; set; }

    public static string Serialize(MatchMessage message) =>
        JsonSerializer.Serialize(message, MatchJsonContext.Default.MatchMessage);

    /// <summary>Devuelve null si no es un mensaje válido.</summary>
    public static MatchMessage? TryParse(string json)
    {
        if (json.Length > RelayProtocol.MaxMessageBytes)
        {
            return null;
        }

        try
        {
            var message = JsonSerializer.Deserialize(json, MatchJsonContext.Default.MatchMessage);
            if (message is null)
            {
                return null;
            }

            var valid = message.Type switch
            {
                MessageTypes.Hello => message.Band is { Length: > 0 and <= 4096 } && ValidRound(message) && ValidMembers(message) && ValidCounters(message)
                    && ValidIndices(message.Pictures) && ValidMission(message) && ValidReady(message) && ValidMap(message),
                MessageTypes.Photo => ValidPhoto(message),
                MessageTypes.Status => message.Members is not null && ValidMembers(message) && ValidCounters(message),
                MessageTypes.Round => message.Round is not null && message.Stamp is not null && ValidRound(message),
                MessageTypes.Mission => message.MissionStamp is not null && ValidMission(message),
                MessageTypes.Map => message.MapStamp is not null && ValidMap(message),
                MessageTypes.Ready => message.Stamp is not null && ValidRound(message) && ValidReady(message),
                MessageTypes.Bye => true,
                _ => false,
            };
            return valid ? message : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool ValidRound(MatchMessage m) =>
        m.Round is null or (>= 1 and <= ActiveMatch.MaxRound) && m.Stamp is null or (>= 0 and <= ActiveMatch.MaxRoundStamp);

    private static bool ValidMap(MatchMessage m) =>
        (m.Map is null || (m.Map.Length <= MatchMap.MaxQueryLength && MatchMap.FromQuery(m.Map) is not null))
        && m.MapStamp is null or (>= 0 and <= ActiveMatch.MaxRoundStamp);

    private static bool ValidMission(MatchMessage m) =>
        m.Mission is null or { Length: > 0 and <= MaxMissionId } && m.MissionStamp is null or (>= 0 and <= ActiveMatch.MaxRoundStamp);

    private static bool ValidReady(MatchMessage m) =>
        m.Ready is null or (>= 1 and <= ActiveMatch.MaxRound);

    private static bool ValidMembers(MatchMessage m) =>
        m.Members is null || m.Members.Count <= MaxMembers;

    private static bool ValidIndices(List<int>? indices) =>
        indices is null || (indices.Count <= MaxMembers && indices.All(i => i is >= 0 and < MaxMembers));

    /// <summary>O pide fotos, o trae una (oficial o propia), nunca varias cosas a la vez.</summary>
    private static bool ValidPhoto(MatchMessage m) => m.Need is not null
        ? ValidIndices(m.Need) && m.Index is null && m.Url is null && m.Image is null
        : m.Index is >= 0 and < MaxMembers
            && (m.Url is { Length: > 0 and <= MaxUrlLength }
                ? m.Image is null
                : m.Image is { Length: > 0 and <= MaxImageChars } && m.Mime is { Length: > 0 and <= 20 });

    private static bool ValidCounters(MatchMessage m) =>
        m.Score is null or (>= 0 and <= ActiveMatch.MaxCount)
        && (m.Counters is null || (m.Counters.Count <= MaxCounters
            && m.Counters.All(c => c.Key.Length is > 0 and <= MaxCounterKey && c.Value is >= 0 and <= ActiveMatch.MaxCount)));
}

public sealed class MemberFlags
{
    [JsonPropertyName("a")] public bool Activated { get; set; }

    [JsonPropertyName("d")] public bool Down { get; set; }

    /// <summary>Infiltrada: el rival no la ve hasta que aparece.</summary>
    [JsonPropertyName("h")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Hidden { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    MaxDepth = 8)]
[JsonSerializable(typeof(MatchMessage))]
[JsonSerializable(typeof(ActiveMatch))]
public sealed partial class MatchJsonContext : JsonSerializerContext;
