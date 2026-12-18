namespace Punkartuchera.Core.Players;

/// <summary>Cuenta de la web de Punkapocalyptic con la que se ha entrado.</summary>
public sealed record PlayerAccount(string Id, string Alias);

/// <summary>
/// Zona general de un jugador: ciudad, país y el centro de esa ciudad.
/// Nunca la calle ni las coordenadas del propio jugador.
/// </summary>
public sealed record PlayerPlace(string City, string Country, double Latitude, double Longitude)
{
    public string Label => $"{City}, {Country}";
}

/// <summary>Ficha de búsqueda: dónde juega, hasta dónde se le enseña y si está buscando.</summary>
public sealed record SearchProfile(PlayerPlace Place, int RadiusKm, bool Active, DateTimeOffset UpdatedAt);

/// <summary>Jugador que sale en una búsqueda. La distancia llega ya redondeada.</summary>
public sealed record FoundPlayer(string Id, string Alias, string City, string Country, int DistanceKm);

public sealed record ChatSummary(string Id, string PlayerId, string PlayerAlias, string? LastText, DateTimeOffset? LastAt, int Unread);

public sealed record ChatMessage(string Id, string ChatId, bool Mine, string Text, DateTimeOffset SentAt);

/// <summary>
/// API de jugadores de Punkapocalyptic. Todos los datos (cuenta, ficha, mensajes) los guarda
/// Punkapocalyptic: la app solo los pide y los enseña, sin copiarlos en ningún sitio.
/// </summary>
public interface IPlayerFinderApi
{
    /// <summary>True mientras sea la versión de prueba con jugadores inventados.</summary>
    bool IsSimulated { get; }

    /// <summary>Llega un mensaje nuevo mientras la app está abierta.</summary>
    event Action<ChatMessage>? MessageReceived;

    Task<PlayerAccount?> GetAccountAsync(CancellationToken cancellationToken = default);

    Task<PlayerAccount> SignInAsync(CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);

    /// <summary>Ciudad más cercana a unas coordenadas que ya vienen redondeadas con <see cref="Geo.Blur"/>.</summary>
    Task<PlayerPlace?> FindPlaceAsync(double latitude, double longitude, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PlayerPlace>> SearchPlacesAsync(string query, CancellationToken cancellationToken = default);

    Task<SearchProfile?> GetProfileAsync(CancellationToken cancellationToken = default);

    Task<SearchProfile> SaveProfileAsync(PlayerPlace place, int radiusKm, bool active, CancellationToken cancellationToken = default);

    Task DeleteProfileAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FoundPlayer>> FindPlayersAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatSummary>> GetChatsAsync(CancellationToken cancellationToken = default);

    Task<ChatSummary> OpenChatAsync(string playerId, CancellationToken cancellationToken = default);

    /// <summary>Mensajes de la conversación, del más antiguo al más nuevo. Los marca como leídos.</summary>
    Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(string chatId, CancellationToken cancellationToken = default);

    Task<ChatMessage> SendMessageAsync(string chatId, string text, CancellationToken cancellationToken = default);

    Task DeleteChatAsync(string chatId, CancellationToken cancellationToken = default);

    Task BlockAsync(string playerId, CancellationToken cancellationToken = default);

    Task ReportAsync(string playerId, string reason, CancellationToken cancellationToken = default);
}

/// <summary>Fallo de la API contado en cristiano para enseñarlo tal cual.</summary>
public sealed class PlayerFinderException(string message) : Exception(message);

public static class PlayerFinderRules
{
    public static IReadOnlyList<int> RadiusOptions { get; } = [10, 25, 50, 100, 200];

    public const int DefaultRadiusKm = 50;

    public const int MaxMessageLength = 1000;

    /// <summary>
    /// Dos jugadores se ven solo si cada uno está dentro del radio del otro:
    /// nadie aparece a quien está más lejos de lo que quiere moverse.
    /// </summary>
    public static bool SeeEachOther(SearchProfile mine, SearchProfile theirs, double distanceKm) =>
        distanceKm <= mine.RadiusKm && distanceKm <= theirs.RadiusKm;

    /// <summary>Quita espacios de sobra y corta lo que pase del máximo. Null si no queda nada.</summary>
    public static string? CleanMessage(string? text)
    {
        var clean = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0)
        {
            return null;
        }

        return clean.Length <= MaxMessageLength ? clean : clean[..MaxMessageLength];
    }
}

public static class Geo
{
    private const double EarthRadiusKm = 6371;

    /// <summary>Paso de redondeo de las coordenadas antes de salir del móvil: 0,05° son unos 5 km.</summary>
    public const double BlurStep = 0.05;

    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    public static double DistanceKm(PlayerPlace a, PlayerPlace b) => DistanceKm(a.Latitude, a.Longitude, b.Latitude, b.Longitude);

    /// <summary>Redondea unas coordenadas a la rejilla de <see cref="BlurStep"/> para que no señalen ninguna casa.</summary>
    public static (double Latitude, double Longitude) Blur(double latitude, double longitude) =>
        (Snap(latitude), Snap(longitude));

    /// <summary>Distancia para enseñar: 0 si está a menos de 5 km, si no en saltos de 5 km.</summary>
    public static int RoundForDisplay(double distanceKm) =>
        distanceKm < 5 ? 0 : (int)(Math.Round(distanceKm / 5, MidpointRounding.AwayFromZero) * 5);

    private static double Snap(double value) => Math.Round(Math.Round(value / BlurStep) * BlurStep, 2);
}
