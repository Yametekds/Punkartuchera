using System.Text.Json;
using System.Text.Json.Nodes;
using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Models;
using Punkartuchera.Core.Rules;
using Punkartuchera.Core.Sharing;
using Punkartuchera.Core.Storage;
using Punkartuchera.Core.Tournaments;
using Punkartuchera.Core.Users;
using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.Core.Tests;

public class OnlineTournamentTests
{
    private static readonly RulebookCatalog Rules = new(RulebookLoader.LoadEmbedded());

    private readonly FakeServer _server = new();
    private readonly Phone _organizer;
    private readonly Phone _ana;
    private readonly Phone _beto;

    public OnlineTournamentTests()
    {
        _organizer = new Phone(_server, "Orga");
        _ana = new Phone(_server, "Ana");
        _beto = new Phone(_server, "Beto");
    }

    [Fact]
    public async Task Players_join_with_the_code_and_their_band_and_everyone_sees_the_list()
    {
        var (t, anaCopy, betoCopy) = await OpenWithTwoPlayersAsync();

        var atOrganizer = await _organizer.Store.GetAsync(t.Id);
        Assert.Equal(["Ana", "Beto"], atOrganizer!.Players.Select(p => p.Name));
        Assert.Equal(["Las Ratas", "Los Oxidados"], atOrganizer.Players.Select(p => p.BandName));
        Assert.All(atOrganizer.Players, p => Assert.True(_organizer.Bands.GetAsync(p.BandId).Result!.IsReadOnly));

        var anaView = (await _ana.Store.GetAsync(anaCopy.Id))!;
        Assert.Equal("Torneo del garaje", anaView.Name);
        Assert.Equal(["Ana", "Beto"], anaView.Players.Select(p => p.Name));
        Assert.Equal(atOrganizer.Players[0].Id, anaView.Online!.PlayerId);
        Assert.Equal(atOrganizer.Players[1].Id, (await _beto.Store.GetAsync(betoCopy.Id))!.Online!.PlayerId);
    }

    [Fact]
    public async Task Pairings_reach_the_players_as_soon_as_the_organizer_draws()
    {
        var (t, anaCopy, _) = await OpenWithTwoPlayersAsync();

        await _organizer.Tournaments.StartAsync(t.Id);

        var anaView = (await _ana.Store.GetAsync(anaCopy.Id))!;
        Assert.True(anaView.Started);
        Assert.Single(anaView.CurrentRound!.Pairings);
        Assert.True(_ana.ChangedCount(anaCopy.Id) > 0);
    }

    [Fact]
    public async Task Result_is_recorded_when_both_players_mark_the_same()
    {
        var (t, anaCopy, betoCopy) = await StartedWithTwoPlayersAsync();
        var table = (await _organizer.Store.GetAsync(t.Id))!.CurrentRound!.Pairings[0];

        await _ana.Online.ReportAsync(anaCopy.Id, 1, table.Table, MatchOutcome.WinA, 12, 7, new ResultExtras(2, 1));
        Assert.Null((await _organizer.Store.GetAsync(t.Id))!.CurrentRound!.Pairings[0].Result);
        var waiting = (await _beto.Store.GetAsync(betoCopy.Id))!.Online!.Tables.Single();
        Assert.Single(waiting.By);
        Assert.False(waiting.Conflict);

        await _beto.Online.ReportAsync(betoCopy.Id, 1, table.Table, MatchOutcome.WinA, 12, 7, new ResultExtras(2, 1));

        var result = (await _organizer.Store.GetAsync(t.Id))!.CurrentRound!.Pairings[0].Result!;
        Assert.Equal(ResultSource.Players, result.Source);
        Assert.Equal((12, 7, 2, 1), (result.ScoreA, result.ScoreB, result.ScenarioA, result.ScenarioB));
        var anaView = (await _ana.Store.GetAsync(anaCopy.Id))!;
        Assert.NotNull(anaView.CurrentRound!.Pairings[0].Result);
        Assert.Null(anaView.Online!.PendingReport);
        Assert.Equal(3, TournamentStandings.Compute(anaView).First().Points);
    }

    [Fact]
    public async Task Different_results_alert_the_organizer_and_record_nothing()
    {
        var (t, anaCopy, betoCopy) = await StartedWithTwoPlayersAsync();
        var conflicts = new List<int>();
        _organizer.Online.Conflict += (_, table) =>
        {
            conflicts.Add(table);
            return Task.CompletedTask;
        };

        await _ana.Online.ReportAsync(anaCopy.Id, 1, 1, MatchOutcome.WinA, 12, 7, ResultExtras.None);
        await _beto.Online.ReportAsync(betoCopy.Id, 1, 1, MatchOutcome.WinB, 7, 12, ResultExtras.None);

        Assert.Equal([1], conflicts);
        var atOrganizer = (await _organizer.Store.GetAsync(t.Id))!;
        Assert.Null(atOrganizer.CurrentRound!.Pairings[0].Result);
        Assert.Equal(2, atOrganizer.Online!.Reports.Count);
        Assert.True((await _ana.Store.GetAsync(anaCopy.Id))!.Online!.Tables.Single().Conflict);

        var betoId = (await _beto.Store.GetAsync(betoCopy.Id))!.Online!.PlayerId!.Value;
        await _organizer.Online.AcceptReportAsync(t.Id, 1, 1, betoId);

        atOrganizer = (await _organizer.Store.GetAsync(t.Id))!;
        Assert.Equal(MatchOutcome.WinB, atOrganizer.CurrentRound!.Pairings[0].Result!.Outcome);
        Assert.Empty(atOrganizer.Online!.Reports);
        Assert.Empty((await _ana.Store.GetAsync(anaCopy.Id))!.Online!.Tables);
    }

    [Fact]
    public async Task Players_cannot_change_the_tournament_or_report_other_tables()
    {
        var (_, anaCopy, _) = await StartedWithTwoPlayersAsync();
        var playerId = (await _ana.Store.GetAsync(anaCopy.Id))!.Players[0].Id;

        await Assert.ThrowsAsync<TournamentException>(() => _ana.Tournaments.SetDroppedAsync(anaCopy.Id, playerId, true));
        await Assert.ThrowsAsync<TournamentException>(() => _ana.Tournaments.NextRoundAsync(anaCopy.Id));
        await Assert.ThrowsAsync<TournamentException>(() => _ana.Online.ReportAsync(anaCopy.Id, 1, 9, MatchOutcome.Draw, 0, 0, ResultExtras.None));
    }

    [Fact]
    public async Task A_report_sent_while_the_organizer_is_offline_arrives_when_it_reconnects()
    {
        var (t, anaCopy, betoCopy) = await StartedWithTwoPlayersAsync();
        await _organizer.Online.DisconnectAsync();

        await _ana.Online.ReportAsync(anaCopy.Id, 1, 1, MatchOutcome.Draw, 5, 5, ResultExtras.None);
        await _beto.Online.ReportAsync(betoCopy.Id, 1, 1, MatchOutcome.Draw, 5, 5, ResultExtras.None);
        Assert.Null((await _organizer.Store.GetAsync(t.Id))!.CurrentRound!.Pairings[0].Result);

        await _organizer.Online.ConnectAsync(t.Id);

        Assert.Equal(ResultSource.Players, (await _organizer.Store.GetAsync(t.Id))!.CurrentRound!.Pairings[0].Result!.Source);
        Assert.NotNull((await _ana.Store.GetAsync(anaCopy.Id))!.CurrentRound!.Pairings[0].Result);
    }

    [Fact]
    public async Task A_player_who_connects_late_gets_the_last_state_even_if_the_organizer_is_offline()
    {
        var (t, anaCopy, _) = await StartedWithTwoPlayersAsync();
        await _ana.Online.DisconnectAsync();
        await _organizer.Tournaments.RecordResultAsync(t.Id, 1, 1, MatchOutcome.WinA, 10, 3);
        await _organizer.Online.DisconnectAsync();

        await _ana.Online.ConnectAsync(anaCopy.Id);

        Assert.NotNull((await _ana.Store.GetAsync(anaCopy.Id))!.CurrentRound!.Pairings[0].Result);
    }

    [Fact]
    public async Task Closing_the_code_ends_it_for_everyone_and_keeps_the_copies()
    {
        var (t, anaCopy, _) = await StartedWithTwoPlayersAsync();

        await _organizer.Online.CloseAsync(t.Id);

        Assert.True((await _organizer.Store.GetAsync(t.Id))!.Online!.Closed);
        var anaView = (await _ana.Store.GetAsync(anaCopy.Id))!;
        Assert.True(anaView.Online!.Closed);
        Assert.True(anaView.Started);
        await Assert.ThrowsAsync<TournamentException>(() => _ana.Online.JoinAsync(t.Online!.Code, _ana.BandId));
    }

    [Fact]
    public async Task A_player_already_in_the_tournament_gets_back_in_from_another_phone()
    {
        var (t, _, _) = await StartedWithTwoPlayersAsync();
        var anaAgain = new Phone(_server, "Ana");
        await anaAgain.Bands.SaveAsync((await _ana.Bands.GetAsync(_ana.BandId))!);
        var code = (await _organizer.Store.GetAsync(t.Id))!.Online!.Code;

        var copy = await anaAgain.Online.JoinAsync(code, _ana.BandId);

        var atOrganizer = (await _organizer.Store.GetAsync(t.Id))!;
        Assert.Equal(2, atOrganizer.Players.Count);
        Assert.Equal(atOrganizer.Players[0].Id, (await anaAgain.Store.GetAsync(copy.Id))!.Online!.PlayerId);
    }

    [Fact]
    public async Task Nobody_new_gets_in_once_the_tournament_has_started()
    {
        var (t, _, _) = await StartedWithTwoPlayersAsync();
        var late = new Phone(_server, "Tardón");
        var code = (await _organizer.Store.GetAsync(t.Id))!.Online!.Code;

        var copy = await late.Online.JoinAsync(code, late.BandId);

        Assert.Equal(2, (await _organizer.Store.GetAsync(t.Id))!.Players.Count);
        Assert.Null((await late.Store.GetAsync(copy.Id))!.Online!.PlayerId);
    }

    [Fact]
    public async Task Organizer_who_plays_marks_their_table_and_it_counts_when_the_rival_agrees()
    {
        var (t, anaCopy) = await StartedWithOrganizerPlayingAsync();
        var table = t.CurrentRound!.Pairings.Single();

        await _ana.Online.ReportAsync(anaCopy.Id, 1, table.Table, MatchOutcome.WinA, 9, 3, ResultExtras.None);
        await _organizer.Online.ReportAsync(t.Id, 1, table.Table, MatchOutcome.WinA, 9, 3, ResultExtras.None);

        var result = (await _organizer.Store.GetAsync(t.Id))!.CurrentRound!.Pairings[0].Result!;
        Assert.Equal(ResultSource.Players, result.Source);
        var anaView = (await _ana.Store.GetAsync(anaCopy.Id))!;
        Assert.NotNull(anaView.CurrentRound!.Pairings[0].Result);
        Assert.Equal(t.HostPlayerId, anaView.HostPlayerId);
        Assert.Equal("Orga", anaView.HostPlayer!.Name);
    }

    [Fact]
    public async Task Organizer_who_plays_and_disagrees_with_the_rival_gets_the_usual_alert()
    {
        var (t, anaCopy) = await StartedWithOrganizerPlayingAsync();
        var conflicts = new List<int>();
        _organizer.Online.Conflict += (_, table) =>
        {
            conflicts.Add(table);
            return Task.CompletedTask;
        };

        await _organizer.Online.ReportAsync(t.Id, 1, 1, MatchOutcome.WinA, 9, 3, ResultExtras.None);
        Assert.Null((await _organizer.Store.GetAsync(t.Id))!.CurrentRound!.Pairings[0].Result);
        await _ana.Online.ReportAsync(anaCopy.Id, 1, 1, MatchOutcome.WinB, 3, 9, ResultExtras.None);

        Assert.Equal([1], conflicts);
        Assert.Null((await _organizer.Store.GetAsync(t.Id))!.CurrentRound!.Pairings[0].Result);
        Assert.True((await _ana.Store.GetAsync(anaCopy.Id))!.Online!.Tables.Single().Conflict);
    }

    [Fact]
    public async Task Organizer_who_only_directs_cannot_mark_a_result_as_a_player()
    {
        var (t, _, _) = await StartedWithTwoPlayersAsync();

        await Assert.ThrowsAsync<TournamentException>(() => _organizer.Online.ReportAsync(t.Id, 1, 1, MatchOutcome.Draw, 0, 0, ResultExtras.None));
    }

    [Fact]
    public async Task Nobody_can_take_the_organizer_seat_with_the_same_band()
    {
        var t = await _organizer.Tournaments.OpenAsync("Torneo del garaje");
        t = await _organizer.Online.GoOnlineAsync(t.Id);
        t = await _organizer.Tournaments.SetHostBandAsync(t.Id, _organizer.BandId);
        // La misma banda restaurada desde una copia de seguridad en otro móvil.
        await _ana.Bands.SaveAsync(new Band { Id = _organizer.BandId, Name = "Banda de Orga", FactionId = "chatarreros" });

        await _ana.Online.JoinAsync(t.Online!.Code, _organizer.BandId);

        var atOrganizer = (await _organizer.Store.GetAsync(t.Id))!;
        Assert.Single(atOrganizer.Players);
        Assert.Empty(atOrganizer.Online!.Seats);
    }

    [Fact]
    public void Messages_from_players_are_validated()
    {
        Assert.False(TournamentMessage.TryParse("""{"type":"report","from":"x","round":1,"table":1,"outcome":"WinA","a":-1,"b":3}""", out _));
        Assert.False(TournamentMessage.TryParse("""{"type":"report","round":1,"table":1,"outcome":"WinA","a":1,"b":3}""", out _));
        Assert.False(TournamentMessage.TryParse("""{"type":"report","from":"x","round":1,"table":1,"outcome":"WinA","a":1,"b":3,"wa":true,"wb":true}""", out _));
        Assert.False(TournamentMessage.TryParse("""{"type":"state","t":{"n":"x","p":[],"r":[{"number":1,"pairings":[{"table":1,"playerA":"6f1d2b0e-0000-0000-0000-000000000001"}]}]}}""", out _));
        Assert.False(TournamentMessage.TryParse("""{"type":"hello"}""", out _));
        Assert.True(TournamentMessage.TryParse("""{"type":"report","from":"x","round":1,"table":1,"outcome":"WinA","a":1,"b":3}""", out var ok));
        Assert.Equal(MatchOutcome.WinA, ok.Outcome);
    }

    private async Task<(Tournament Organizer, Tournament Ana, Tournament Beto)> OpenWithTwoPlayersAsync()
    {
        var t = await _organizer.Tournaments.OpenAsync("Torneo del garaje");
        t = await _organizer.Online.GoOnlineAsync(t.Id);
        var ana = await _ana.Online.JoinAsync(t.Online!.Code.ToLowerInvariant(), _ana.BandId);
        var beto = await _beto.Online.JoinAsync(t.Online.Code, _beto.BandId);
        return (t, ana, beto);
    }

    private async Task<(Tournament Organizer, Tournament Ana, Tournament Beto)> StartedWithTwoPlayersAsync()
    {
        var (t, ana, beto) = await OpenWithTwoPlayersAsync();
        // Los resultados se marcan en el orden de la mesa (A y B), así que da igual quién sea A.
        t = await _organizer.Tournaments.StartAsync(t.Id);
        return (t, ana, beto);
    }

    private async Task<(Tournament Organizer, Tournament Ana)> StartedWithOrganizerPlayingAsync()
    {
        var t = await _organizer.Tournaments.OpenAsync("Torneo del garaje");
        t = await _organizer.Online.GoOnlineAsync(t.Id);
        await _organizer.Tournaments.SetHostBandAsync(t.Id, _organizer.BandId);
        var ana = await _ana.Online.JoinAsync(t.Online!.Code, _ana.BandId);
        t = await _organizer.Tournaments.StartAsync(t.Id);
        return (t, ana);
    }

    private sealed class Phone
    {
        private readonly Dictionary<Guid, int> _changes = [];

        public Phone(FakeServer server, string nickname)
        {
            Profile.SaveAsync(new UserProfile { Nickname = nickname }).GetAwaiter().GetResult();
            Exchange = new BandExchangeService(Bands, new InMemoryPhotoStore(), Rules, Profile);
            Tournaments = new TournamentService(Store, Bands, Profile);
            Relay = new FakeRelay(server);
            Online = new OnlineTournamentService(Tournaments, Store, Relay, Exchange, Profile);
            Online.Changed += id =>
            {
                _changes[id] = _changes.GetValueOrDefault(id) + 1;
                return Task.CompletedTask;
            };

            var band = new Band
            {
                Name = nickname switch { "Ana" => "Las Ratas", "Beto" => "Los Oxidados", _ => $"Banda de {nickname}" },
                FactionId = "chatarreros",
            };
            Bands.SaveAsync(band).GetAwaiter().GetResult();
            BandId = band.Id;
        }

        public InMemoryBandRepository Bands { get; } = new();

        public InMemoryUserProfileStore Profile { get; } = new();

        public InMemoryTournamentStore Store { get; } = new();

        public BandExchangeService Exchange { get; }

        public TournamentService Tournaments { get; }

        public FakeRelay Relay { get; }

        public OnlineTournamentService Online { get; }

        public Guid BandId { get; }

        public int ChangedCount(Guid id) => _changes.GetValueOrDefault(id);
    }

    /// <summary>Lo mismo que hace el relé con un torneo: el estado del organizador a todos y se guarda; lo de un jugador, al organizador con "from".</summary>
    private sealed class FakeServer
    {
        private readonly Dictionary<string, Room> _rooms = [];
        private readonly Queue<(FakeRelay To, string Message)> _queue = [];
        private bool _pumping;

        /// <summary>
        /// Como la red de verdad: un mensaje se entrega cuando el que lo manda ha acabado lo suyo,
        /// no en medio. Al volver la primera llamada ya se ha entregado todo.
        /// </summary>
        public async Task PostAsync(FakeRelay to, string message)
        {
            _queue.Enqueue((to, message));
            if (_pumping)
            {
                return;
            }

            _pumping = true;
            try
            {
                while (_queue.TryDequeue(out var next))
                {
                    await next.To.DeliverAsync(next.Message);
                }
            }
            finally
            {
                _pumping = false;
            }
        }

        public RelayTicket Create(FakeRelay host)
        {
            var code = MatchCode.Generate();
            var id = Guid.NewGuid().ToString("N");
            _rooms[code] = new Room { HostId = id };
            return new RelayTicket(code, id, "llave-" + id, true, DateTimeOffset.UtcNow.AddDays(1));
        }

        public RelayTicket? Join(string code)
        {
            if (!_rooms.TryGetValue(code, out var room))
            {
                return null;
            }

            var id = Guid.NewGuid().ToString("N");
            room.Players.Add(id);
            return new RelayTicket(code, id, "llave-" + id, false, DateTimeOffset.UtcNow.AddDays(1));
        }

        public bool Knows(RelayTicket ticket) =>
            _rooms.TryGetValue(ticket.Code, out var room) && (room.HostId == ticket.PlayerId || room.Players.Contains(ticket.PlayerId));

        public async Task ConnectedAsync(RelayTicket ticket, FakeRelay relay)
        {
            var room = _rooms[ticket.Code];
            room.Connected[ticket.PlayerId] = relay;
            if (!ticket.IsHost && room.LastState is { } state)
            {
                await PostAsync(relay, state);
            }
        }

        public void Disconnected(RelayTicket ticket)
        {
            if (_rooms.TryGetValue(ticket.Code, out var room))
            {
                room.Connected.Remove(ticket.PlayerId);
            }
        }

        public async Task SendAsync(RelayTicket ticket, string message)
        {
            var room = _rooms[ticket.Code];
            if (ticket.IsHost)
            {
                room.LastState = message;
                foreach (var (id, relay) in room.Connected.ToList())
                {
                    if (id != room.HostId)
                    {
                        await PostAsync(relay, message);
                    }
                }

                return;
            }

            var node = JsonNode.Parse(message)!.AsObject();
            node["from"] = ticket.PlayerId;
            if (room.Connected.TryGetValue(room.HostId, out var host))
            {
                await PostAsync(host, node.ToJsonString());
            }
        }

        public async Task LeaveAsync(RelayTicket ticket)
        {
            var room = _rooms[ticket.Code];
            if (ticket.IsHost)
            {
                _rooms.Remove(ticket.Code);
                foreach (var (id, relay) in room.Connected.ToList())
                {
                    if (id != room.HostId)
                    {
                        await PostAsync(relay, """{"type":"bye"}""");
                    }
                }

                return;
            }

            room.Players.Remove(ticket.PlayerId);
            room.Connected.Remove(ticket.PlayerId);
            if (room.Connected.TryGetValue(room.HostId, out var host))
            {
                await PostAsync(host, JsonSerializer.Serialize(new { type = "left", from = ticket.PlayerId }));
            }
        }

        private sealed class Room
        {
            public required string HostId { get; init; }

            public HashSet<string> Players { get; } = [];

            public Dictionary<string, FakeRelay> Connected { get; } = [];

            public string? LastState { get; set; }
        }
    }

    private sealed class FakeRelay(FakeServer server) : ITournamentRelay
    {
        private Func<string, Task>? _onMessage;
        private RelayTicket? _ticket;

        public bool IsConfigured => true;

        public Task<RelayTicket> CreateAsync(CancellationToken cancellationToken = default) => Task.FromResult(server.Create(this));

        public Task<RelayTicket?> JoinAsync(string code, CancellationToken cancellationToken = default) => Task.FromResult(server.Join(code));

        public async Task ConnectAsync(RelayTicket ticket, Func<string, Task> onMessage, Func<RelayStatus, Task> onStatus, CancellationToken cancellationToken = default)
        {
            if (!server.Knows(ticket))
            {
                throw new RelayRejectedException();
            }

            _onMessage = onMessage;
            _ticket = ticket;
            await server.ConnectedAsync(ticket, this);
            await onStatus(RelayStatus.Online);
        }

        public async Task<bool> SendAsync(RelayTicket ticket, string message, CancellationToken cancellationToken = default)
        {
            if (_onMessage is null)
            {
                throw new RelayException("Sin conexión");
            }

            await server.SendAsync(ticket, message);
            return true;
        }

        public Task LeaveAsync(RelayTicket ticket, CancellationToken cancellationToken = default) => server.LeaveAsync(ticket);

        public Task DisconnectAsync()
        {
            if (_ticket is not null)
            {
                server.Disconnected(_ticket);
            }

            _onMessage = null;
            _ticket = null;
            return Task.CompletedTask;
        }

        public Task DeliverAsync(string message) => _onMessage?.Invoke(message) ?? Task.CompletedTask;
    }
}
