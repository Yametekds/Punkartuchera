using System.Text.Json.Serialization;

namespace Punkartuchera.Relay.Contracts;

/// <summary>
/// Lo que el relé devuelve al crear una partida o entrar en ella.
/// <see cref="Token"/> es la llave del jugador: solo la conoce su móvil y el relé guarda su huella (SHA-256).
/// </summary>
public sealed record RelayTicket(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("playerId")] string PlayerId,
    [property: JsonPropertyName("token")] string Token,
    [property: JsonPropertyName("host")] bool IsHost,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

/// <summary>
/// Rutas, nombres y límites que comparten el relé y la app.
/// El relé (carpeta <c>relay</c>, en TypeScript) tiene los mismos valores en <c>src/protocol.ts</c>.
/// </summary>
public static class RelayProtocol
{
    /// <summary>
    /// Tamaño máximo de un mensaje. Cabe una foto reducida de un miembro (unos 20 KB en base64);
    /// la banda en formato QR ocupa como mucho 2400 caracteres.
    /// </summary>
    public const int MaxMessageBytes = 32 * 1024;

    /// <summary>Tamaño máximo del estado de un torneo que manda el organizador a los jugadores.</summary>
    public const int MaxStateBytes = 256 * 1024;

    /// <summary>Subprotocolo del WebSocket. La llave del jugador va como segundo subprotocolo.</summary>
    public const string SubProtocol = "punkartuchera";

    /// <summary>Primer mensaje del relé al aceptar la conexión.</summary>
    public const string Ready = """{"type":"ready"}""";

    /// <summary>Latido: el relé contesta <see cref="Pong"/> a cada <see cref="Ping"/>.</summary>
    public const string Ping = "ping";

    public const string Pong = "pong";

    /// <summary>La llave no vale o la partida ya no existe.</summary>
    public const int CloseRejected = 4401;

    /// <summary>El mismo jugador ha abierto otra conexión.</summary>
    public const int CloseReplaced = 4409;

    /// <summary>La partida se ha cerrado o ha caducado.</summary>
    public const int CloseEnded = 4410;

    public static string CreatePath => RelayRoutes.Matches.CreatePath;

    public static string JoinPath(string code) => RelayRoutes.Matches.JoinPath(code);

    public static string ConnectPath(string code) => RelayRoutes.Matches.ConnectPath(code);

    public static string LeavePath(string code) => RelayRoutes.Matches.LeavePath(code);
}

/// <summary>
/// Rutas de un tipo de sala del relé: partidas (dos jugadores) o torneos (un organizador y sus jugadores).
/// <see cref="MaxIncomingBytes"/> es lo más grande que puede llegar por el WebSocket.
/// </summary>
public sealed record RelayRoutes(string Prefix, int MaxIncomingBytes)
{
    public static RelayRoutes Matches { get; } = new("api/partidas", RelayProtocol.MaxMessageBytes);

    public static RelayRoutes Tournaments { get; } = new("api/torneos", RelayProtocol.MaxStateBytes);

    public string CreatePath => Prefix;

    public string JoinPath(string code) => $"{Prefix}/{code}/entrar";

    public string ConnectPath(string code) => $"{Prefix}/{code}/conexion";

    public string LeavePath(string code) => $"{Prefix}/{code}/salir";
}

public static class MessageTypes
{
    public const string Hello = "hello";
    public const string Status = "status";
    public const string Round = "round";
    public const string Photo = "photo";
    public const string Mission = "mission";
    public const string Map = "map";
    public const string Ready = "ready";
    public const string Bye = "bye";
}

/// <summary>Mensajes de un torneo en línea. <c>left</c> y <c>bye</c> solo los manda el relé.</summary>
public static class TournamentMessageTypes
{
    public const string State = "state";
    public const string Join = "join";
    public const string Report = "report";
    public const string Left = "left";
    public const string Bye = "bye";
}

[JsonSerializable(typeof(RelayTicket))]
public sealed partial class RelayJsonContext : JsonSerializerContext;
