using Punkartuchera.Core.Rules;

namespace Punkartuchera.Core.Players;

/// <summary>
/// Versión de prueba de la API de jugadores: todo vive en memoria y se pierde al recargar.
/// Sirve para enseñar y probar las pantallas hasta que Punkapocalyptic tenga la suya.
/// </summary>
public sealed class SimulatedPlayerFinderApi(TimeProvider? time = null, TimeSpan? replyDelay = null) : IPlayerFinderApi
{
    private static readonly PlayerPlace[] Places =
    [
        new("Alcalá de Henares", "España", 40.482, -3.364),
        new("Madrid", "España", 40.417, -3.704),
        new("Torrejón de Ardoz", "España", 40.460, -3.480),
        new("Guadalajara", "España", 40.633, -3.167),
        new("Getafe", "España", 40.305, -3.732),
        new("Toledo", "España", 39.863, -4.027),
        new("Segovia", "España", 40.948, -4.118),
        new("Cuenca", "España", 40.070, -2.137),
        new("Barcelona", "España", 41.388, 2.170),
        new("Valencia", "España", 39.470, -0.376),
        new("Sevilla", "España", 37.389, -5.984),
        new("Málaga", "España", 36.721, -4.421),
        new("Zaragoza", "España", 41.649, -0.889),
        new("Bilbao", "España", 43.263, -2.935),
        new("Valladolid", "España", 41.652, -4.724),
        new("A Coruña", "España", 43.362, -8.411),
        new("Murcia", "España", 37.992, -1.130),
        new("Palma", "España", 39.570, 2.650),
        new("Las Palmas de Gran Canaria", "España", 28.124, -15.430),
        new("Lisboa", "Portugal", 38.722, -9.139),
        new("Oporto", "Portugal", 41.150, -8.611),
        new("París", "Francia", 48.857, 2.352),
        new("Londres", "Reino Unido", 51.507, -0.128),
        new("Berlín", "Alemania", 52.520, 13.405),
        new("Roma", "Italia", 41.903, 12.496),
        new("Milán", "Italia", 45.464, 9.190),
        new("Ciudad de México", "México", 19.433, -99.133),
        new("Guadalajara", "México", 20.659, -103.349),
        new("Bogotá", "Colombia", 4.711, -74.072),
        new("Lima", "Perú", -12.046, -77.043),
        new("Santiago", "Chile", -33.449, -70.669),
        new("Buenos Aires", "Argentina", -34.604, -58.382),
        new("Montevideo", "Uruguay", -34.901, -56.164),
        new("Nueva York", "Estados Unidos", 40.713, -74.006),
        new("Los Ángeles", "Estados Unidos", 34.052, -118.244),
        new("Tokio", "Japón", 35.690, 139.692),
        new("Sídney", "Australia", -33.869, 151.209),
    ];

    private sealed record FakePlayer(string Id, string Alias, string City, string Country, int RadiusKm, bool Active);

    private static readonly FakePlayer[] Seed =
    [
        new("p1", "Chatarrero Loco", "Madrid", "España", 50, true),
        new("p2", "La Reina del Óxido", "Torrejón de Ardoz", "España", 25, true),
        new("p3", "Dinamo", "Alcalá de Henares", "España", 10, true),
        new("p4", "Sajarratas", "Guadalajara", "España", 100, true),
        new("p5", "Bonzo Quemado", "Getafe", "España", 50, false),
        new("p6", "Craab de Toledo", "Toledo", "España", 100, true),
        new("p7", "Mutante Machaca", "Segovia", "España", 25, true),
        new("p8", "Lucky", "Barcelona", "España", 200, true),
        new("p9", "Sirena Oxidada", "Valencia", "España", 200, true),
        new("p10", "Gaviota Punk", "Lisboa", "Portugal", 200, true),
        new("p11", "Tlacuache", "Ciudad de México", "México", 50, true),
        new("p12", "El Gaucho Tóxico", "Buenos Aires", "Argentina", 100, true),
    ];

    private static readonly string[] Replies =
    [
        "¡Hombre! Por fin alguien con ganas de bronca. ¿Qué banda llevas?",
        "Yo juego los sábados por la tarde. ¿Te viene bien?",
        "Tengo mesa y escenografía de sobra, tú trae las balas.",
        "Llevo Chatarreros a 350 puntos. Avisado quedas.",
        "Vale, pero luego no llores cuando te arrase el pozo.",
    ];

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly TimeSpan _replyDelay = replyDelay ?? TimeSpan.FromSeconds(2.5);
    private readonly Dictionary<string, Chat> _chats = [];
    private readonly HashSet<string> _blocked = [];
    private readonly List<(string PlayerId, string Reason)> _reports = [];
    private readonly Lock _gate = new();
    private PlayerAccount? _account;
    private SearchProfile? _profile;
    private int _nextId;

    private sealed class Chat(string id, FakePlayer player)
    {
        public string Id { get; } = id;
        public FakePlayer Player { get; } = player;
        public List<ChatMessage> Messages { get; } = [];
        public int Unread { get; set; }
        public int Replies { get; set; }
    }

    public bool IsSimulated => true;

    public event Action<ChatMessage>? MessageReceived;

    /// <summary>Denuncias enviadas, para comprobarlas en las pruebas.</summary>
    public IReadOnlyList<(string PlayerId, string Reason)> Reports => _reports;

    public Task<PlayerAccount?> GetAccountAsync(CancellationToken cancellationToken = default) => Task.FromResult(_account);

    public Task<PlayerAccount> SignInAsync(CancellationToken cancellationToken = default)
    {
        _account ??= new PlayerAccount("yo", "Superviviente de pruebas");
        return Task.FromResult(_account);
    }

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _account = null;
            _profile = null;
            _chats.Clear();
            _blocked.Clear();
        }

        return Task.CompletedTask;
    }

    public Task<PlayerPlace?> FindPlaceAsync(double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        var nearest = Places.MinBy(p => Geo.DistanceKm(latitude, longitude, p.Latitude, p.Longitude))!;
        return Task.FromResult(Geo.DistanceKm(latitude, longitude, nearest.Latitude, nearest.Longitude) <= 100 ? nearest : null);
    }

    public Task<IReadOnlyList<PlayerPlace>> SearchPlacesAsync(string query, CancellationToken cancellationToken = default)
    {
        var folded = RulesText.Fold(query).Trim();
        IReadOnlyList<PlayerPlace> found = folded.Length < 2
            ? []
            : Places.Where(p => RulesText.Fold(p.City).Contains(folded, StringComparison.Ordinal))
                .OrderBy(p => RulesText.Fold(p.City).StartsWith(folded, StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(p => p.City, StringComparer.CurrentCulture)
                .Take(8)
                .ToList();
        return Task.FromResult(found);
    }

    public Task<SearchProfile?> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        RequireAccount();
        return Task.FromResult(_profile);
    }

    public Task<SearchProfile> SaveProfileAsync(PlayerPlace place, int radiusKm, bool active, CancellationToken cancellationToken = default)
    {
        RequireAccount();
        if (!PlayerFinderRules.RadiusOptions.Contains(radiusKm))
        {
            throw new PlayerFinderException("Ese radio no vale. Elige uno de la lista.");
        }

        _profile = new SearchProfile(place, radiusKm, active, _time.GetUtcNow());
        return Task.FromResult(_profile);
    }

    public Task DeleteProfileAsync(CancellationToken cancellationToken = default)
    {
        RequireAccount();
        _profile = null;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FoundPlayer>> FindPlayersAsync(CancellationToken cancellationToken = default)
    {
        RequireAccount();
        var mine = _profile ?? throw new PlayerFinderException("Primero apunta tu zona y guarda la ficha.");
        IReadOnlyList<FoundPlayer> found = Seed
            .Where(p => p.Active && !_blocked.Contains(p.Id))
            .Select(p => (Player: p, Place: PlaceOf(p), Profile: ProfileOf(p)))
            .Select(x => (x.Player, x.Place, Distance: Geo.DistanceKm(mine.Place, x.Place), x.Profile))
            .Where(x => PlayerFinderRules.SeeEachOther(mine, x.Profile, x.Distance))
            .OrderBy(x => x.Distance)
            .Select(x => new FoundPlayer(x.Player.Id, x.Player.Alias, x.Place.City, x.Place.Country, Geo.RoundForDisplay(x.Distance)))
            .ToList();
        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<ChatSummary>> GetChatsAsync(CancellationToken cancellationToken = default)
    {
        RequireAccount();
        lock (_gate)
        {
            IReadOnlyList<ChatSummary> chats = _chats.Values
                .Select(Summary)
                .OrderByDescending(c => c.LastAt ?? DateTimeOffset.MinValue)
                .ToList();
            return Task.FromResult(chats);
        }
    }

    public Task<ChatSummary> OpenChatAsync(string playerId, CancellationToken cancellationToken = default)
    {
        RequireAccount();
        var player = Seed.FirstOrDefault(p => p.Id == playerId && !_blocked.Contains(p.Id))
            ?? throw new PlayerFinderException("Ese jugador ya no está por aquí.");
        lock (_gate)
        {
            var chat = _chats.Values.FirstOrDefault(c => c.Player.Id == playerId);
            if (chat is null)
            {
                chat = new Chat($"c{++_nextId}", player);
                _chats[chat.Id] = chat;
            }

            return Task.FromResult(Summary(chat));
        }
    }

    public Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(string chatId, CancellationToken cancellationToken = default)
    {
        RequireAccount();
        lock (_gate)
        {
            var chat = Find(chatId);
            chat.Unread = 0;
            return Task.FromResult<IReadOnlyList<ChatMessage>>(chat.Messages.ToList());
        }
    }

    public Task<ChatMessage> SendMessageAsync(string chatId, string text, CancellationToken cancellationToken = default)
    {
        RequireAccount();
        var clean = PlayerFinderRules.CleanMessage(text) ?? throw new PlayerFinderException("Un mensaje vacío no asusta a nadie. Escribe algo.");
        ChatMessage message;
        Chat chat;
        lock (_gate)
        {
            chat = Find(chatId);
            message = new ChatMessage($"m{++_nextId}", chat.Id, true, clean, _time.GetUtcNow());
            chat.Messages.Add(message);
        }

        _ = ReplyLaterAsync(chat);
        return Task.FromResult(message);
    }

    public Task DeleteChatAsync(string chatId, CancellationToken cancellationToken = default)
    {
        RequireAccount();
        lock (_gate)
        {
            _chats.Remove(chatId);
        }

        return Task.CompletedTask;
    }

    public Task BlockAsync(string playerId, CancellationToken cancellationToken = default)
    {
        RequireAccount();
        lock (_gate)
        {
            _blocked.Add(playerId);
            foreach (var chat in _chats.Values.Where(c => c.Player.Id == playerId).ToList())
            {
                _chats.Remove(chat.Id);
            }
        }

        return Task.CompletedTask;
    }

    public Task ReportAsync(string playerId, string reason, CancellationToken cancellationToken = default)
    {
        RequireAccount();
        _reports.Add((playerId, reason));
        return Task.CompletedTask;
    }

    private async Task ReplyLaterAsync(Chat chat)
    {
        await Task.Delay(_replyDelay, _time);
        ChatMessage reply;
        lock (_gate)
        {
            if (_account is null || !_chats.ContainsKey(chat.Id) || _blocked.Contains(chat.Player.Id))
            {
                return;
            }

            reply = new ChatMessage($"m{++_nextId}", chat.Id, false, Replies[chat.Replies++ % Replies.Length], _time.GetUtcNow());
            chat.Messages.Add(reply);
            chat.Unread++;
        }

        MessageReceived?.Invoke(reply);
    }

    private void RequireAccount()
    {
        if (_account is null)
        {
            throw new PlayerFinderException("Sin cuenta no hay buscador. Entra con tu cuenta de Punkapocalyptic.");
        }
    }

    private Chat Find(string chatId) =>
        _chats.TryGetValue(chatId, out var chat) ? chat : throw new PlayerFinderException("Esa conversación ya no existe.");

    private static ChatSummary Summary(Chat chat)
    {
        var last = chat.Messages.LastOrDefault();
        return new ChatSummary(chat.Id, chat.Player.Id, chat.Player.Alias, last?.Text, last?.SentAt, chat.Unread);
    }

    private static PlayerPlace PlaceOf(FakePlayer player) =>
        Places.First(p => p.City == player.City && p.Country == player.Country);

    private SearchProfile ProfileOf(FakePlayer player) =>
        new(PlaceOf(player), player.RadiusKm, player.Active, _time.GetUtcNow());
}
