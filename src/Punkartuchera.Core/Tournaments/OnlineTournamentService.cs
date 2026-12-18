using Punkartuchera.Core.Matches;
using Punkartuchera.Core.Sharing;
using Punkartuchera.Core.Storage;
using Punkartuchera.Core.Users;
using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.Core.Tournaments;

/// <summary>
/// Torneo en línea. El móvil del organizador manda: abre el código, apunta a quien entra con su banda
/// y, cada vez que guarda el torneo, manda el estado a todos. Los jugadores tienen una copia de solo
/// lectura que se pone al día sola, y marcan el resultado de su mesa: se apunta cuando los dos de la mesa
/// marcan lo mismo; si no coincide, se avisa al organizador.
/// </summary>
public sealed class OnlineTournamentService : IAsyncDisposable
{
    private readonly TournamentService _tournaments;
    private readonly ITournamentStore _store;
    private readonly ITournamentRelay _relay;
    private readonly BandExchangeService _exchange;
    private readonly IUserProfileStore _profiles;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Guid? _connectedId;
    private RelayTicket? _ticket;

    public OnlineTournamentService(TournamentService tournaments, ITournamentStore store, ITournamentRelay relay, BandExchangeService exchange, IUserProfileStore profiles)
    {
        _tournaments = tournaments;
        _store = store;
        _relay = relay;
        _exchange = exchange;
        _profiles = profiles;
        _tournaments.Saved += PublishAsync;
    }

    /// <summary>False si esta versión de la app no tiene relé: los torneos solo se llevan en un móvil.</summary>
    public bool IsAvailable => _relay.IsConfigured;

    /// <summary>Torneo conectado ahora mismo, si hay alguno.</summary>
    public Guid? ConnectedId => _connectedId;

    public RelayStatus Status { get; private set; } = RelayStatus.Offline;

    /// <summary>Algo ha cambiado en un torneo (llegó un estado, un jugador, un resultado) o en la conexión.</summary>
    public event Func<Guid, Task>? Changed;

    /// <summary>Organizador: los dos jugadores de una mesa han marcado resultados distintos.</summary>
    public event Func<Guid, int, Task>? Conflict;

    /// <summary>Organizador: pide un código al relé para que los jugadores entren y se conecta.</summary>
    /// <exception cref="RelayException">Si no hay relé o no responde.</exception>
    public async Task<Tournament> GoOnlineAsync(Guid tournamentId, CancellationToken cancellationToken = default)
    {
        var tournament = await LoadAsync(tournamentId, cancellationToken);
        if (tournament.IsGuestCopy)
        {
            throw new TournamentException("Este torneo lo lleva el organizador desde su móvil.");
        }

        if (tournament.Online is { Closed: false })
        {
            await ConnectAsync(tournamentId, cancellationToken);
            return (await _store.GetAsync(tournamentId, cancellationToken))!;
        }

        var ticket = await _relay.CreateAsync(cancellationToken);
        tournament.Online = new TournamentLink { Code = ticket.Code, RelayId = ticket.PlayerId, Token = ticket.Token, IsHost = true };
        await _tournaments.SaveAsync(tournament, cancellationToken);
        await ConnectAsync(tournamentId, cancellationToken);
        return (await _store.GetAsync(tournamentId, cancellationToken))!;
    }

    /// <summary>Jugador: entra con el código y manda su banda. Devuelve su copia del torneo.</summary>
    /// <exception cref="TournamentException">Si no hay ningún torneo con ese código.</exception>
    /// <exception cref="RelayException">Si no hay relé o no responde.</exception>
    public async Task<Tournament> JoinAsync(string code, Guid bandId, CancellationToken cancellationToken = default)
    {
        if (!MatchCode.TryNormalize(code, out var normalized))
        {
            throw new TournamentException("Ese código no es válido: son seis letras y números.");
        }

        // Si la banda no se puede mandar, mejor saberlo antes de ocupar un sitio en el torneo.
        await _exchange.ExportQrAsync(bandId, cancellationToken);
        var ticket = await _relay.JoinAsync(normalized, cancellationToken)
            ?? throw new TournamentException("No hay ningún torneo abierto con ese código. ¿Lo has copiado bien?");

        var copy = new Tournament
        {
            Name = $"Torneo {ticket.Code}",
            Online = new TournamentLink { Code = ticket.Code, RelayId = ticket.PlayerId, Token = ticket.Token, IsHost = false, BandId = bandId },
        };
        await _store.SaveAsync(copy, cancellationToken);
        await ConnectAsync(copy.Id, cancellationToken);
        return (await _store.GetAsync(copy.Id, cancellationToken))!;
    }

    /// <summary>Se conecta (o sigue conectado) al torneo que se está viendo, si va en línea.</summary>
    public async Task ConnectAsync(Guid tournamentId, CancellationToken cancellationToken = default)
    {
        var tournament = await _store.GetAsync(tournamentId, cancellationToken);
        if (tournament?.Online is not { Closed: false } link || !_relay.IsConfigured)
        {
            return;
        }

        if (_connectedId == tournamentId && Status is RelayStatus.Online or RelayStatus.Reconnecting or RelayStatus.Connecting)
        {
            return;
        }

        await DisconnectAsync();
        var ticket = new RelayTicket(link.Code, link.RelayId, link.Token, link.IsHost, DateTimeOffset.MaxValue);
        _connectedId = tournamentId;
        _ticket = ticket;
        await SetStatusAsync(RelayStatus.Connecting);
        try
        {
            await _relay.ConnectAsync(ticket, m => OnMessageAsync(tournamentId, m), s => OnStatusAsync(tournamentId, s), cancellationToken);
        }
        catch (RelayRejectedException)
        {
            await MarkClosedAsync(tournamentId);
        }
        catch (RelayException)
        {
            await SetStatusAsync(RelayStatus.Offline);
        }
    }

    public async Task DisconnectAsync()
    {
        _connectedId = null;
        _ticket = null;
        await _relay.DisconnectAsync();
        Status = RelayStatus.Offline;
    }

    /// <summary>Organizador: cierra el código (el torneo sigue en el móvil). Jugador: sale del torneo.</summary>
    public async Task CloseAsync(Guid tournamentId, CancellationToken cancellationToken = default)
    {
        var tournament = await _store.GetAsync(tournamentId, cancellationToken);
        if (tournament?.Online is not { Closed: false } link)
        {
            return;
        }

        try
        {
            await _relay.LeaveAsync(new RelayTicket(link.Code, link.RelayId, link.Token, link.IsHost, DateTimeOffset.MaxValue), cancellationToken);
        }
        catch (RelayException)
        {
            // Sin red: el código caduca solo.
        }

        if (_connectedId == tournamentId)
        {
            await DisconnectAsync();
        }

        await MarkClosedAsync(tournamentId);
    }

    /// <summary>
    /// Jugador: marca el resultado de su mesa y se lo manda al organizador. Si quien marca es la organización
    /// y también juega, cuenta como lo que marca su lado de la mesa.
    /// </summary>
    public async Task<Tournament> ReportAsync(Guid tournamentId, int round, int table, MatchOutcome outcome, int scoreA, int scoreB, ResultExtras extras, CancellationToken cancellationToken = default)
    {
        if (extras.WipeoutA && extras.WipeoutB)
        {
            throw new TournamentException("Solo puede arrasar uno de los dos.");
        }

        await _gate.WaitAsync(cancellationToken);
        Tournament tournament;
        ReportResult hostResult;
        try
        {
            tournament = await LoadAsync(tournamentId, cancellationToken);
            var link = tournament.Online is { Closed: false } open ? open : null;
            var me = link switch
            {
                { IsHost: false, PlayerId: { } player } => player,
                { IsHost: true } when tournament.HostPlayerId is { } host => host,
                _ => throw new TournamentException("Solo los jugadores del torneo pueden marcar su resultado."),
            };

            var pairing = tournament.CurrentRound is { Number: var current } r && current == round
                ? r.Pairings.FirstOrDefault(p => p.Table == table && p.Involves(me) && !p.IsBye)
                : null;
            if (pairing is null)
            {
                throw new TournamentException("Esa no es tu mesa de esta ronda.");
            }

            var report = new TournamentReport
            {
                Round = round,
                Table = table,
                PlayerId = me,
                Outcome = outcome,
                ScoreA = Math.Clamp(scoreA, 0, Tournament.MaxScore),
                ScoreB = Math.Clamp(scoreB, 0, Tournament.MaxScore),
                ScenarioA = Math.Clamp(extras.ScenarioA, 0, Tournament.MaxScenarioPoints),
                ScenarioB = Math.Clamp(extras.ScenarioB, 0, Tournament.MaxScenarioPoints),
                WipeoutA = extras.WipeoutA,
                WipeoutB = extras.WipeoutB,
            };

            if (link!.IsHost)
            {
                hostResult = Receive(tournament, link, report);
                if (hostResult == ReportResult.Ignored)
                {
                    throw new TournamentException("Esa mesa ya tiene resultado.");
                }

                await SaveWithoutPublishingAsync(tournament, cancellationToken);
            }
            else
            {
                hostResult = ReportResult.Ignored;
                link.PendingReport = report;
                await _store.SaveAsync(tournament, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }

        if (tournament.IsGuestCopy)
        {
            await SendPendingReportAsync(tournament);
            return tournament;
        }

        await PublishAsync(tournament);
        if (hostResult == ReportResult.Conflict && Conflict is { } conflict)
        {
            await conflict(tournamentId, table);
        }

        await RaiseChangedAsync(tournamentId);
        return tournament;
    }

    /// <summary>Organizador: apunta la versión de uno de los jugadores de una mesa en la que no coinciden.</summary>
    public async Task<Tournament> AcceptReportAsync(Guid tournamentId, int round, int table, Guid playerId, CancellationToken cancellationToken = default)
    {
        Tournament tournament;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            tournament = await LoadAsync(tournamentId, cancellationToken);
            var report = tournament.Online?.Reports.FirstOrDefault(r => r.Round == round && r.Table == table && r.PlayerId == playerId)
                ?? throw new TournamentException("Ese resultado ya no está pendiente.");
            TournamentService.RecordResult(tournament, round, table, report.Outcome, report.ScoreA, report.ScoreB, ResultSource.Manual, report.Extras);
            await SaveWithoutPublishingAsync(tournament, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        await PublishAsync(tournament);
        return tournament;
    }

    /// <summary>
    /// Guarda sin mandar el estado: se manda después de soltar el turno, para no tener a los demás
    /// esperando mientras sale el mensaje.
    /// </summary>
    private Task SaveWithoutPublishingAsync(Tournament tournament, CancellationToken cancellationToken = default)
    {
        tournament.UpdatedAt = DateTimeOffset.UtcNow;
        return _store.SaveAsync(tournament, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _tournaments.Saved -= PublishAsync;
        await DisconnectAsync();
    }

    private async Task OnStatusAsync(Guid tournamentId, RelayStatus status)
    {
        if (_connectedId != tournamentId)
        {
            return;
        }

        await SetStatusAsync(status);
        if (status != RelayStatus.Online)
        {
            return;
        }

        var tournament = await _store.GetAsync(tournamentId);
        if (tournament?.Online is not { } link)
        {
            return;
        }

        if (link.IsHost)
        {
            await PublishAsync(tournament);
        }
        else
        {
            await SendJoinIfNeededAsync(tournament, onConnect: true);
            await SendPendingReportAsync(tournament);
        }
    }

    private async Task OnMessageAsync(Guid tournamentId, string json)
    {
        if (_connectedId != tournamentId || !TournamentMessage.TryParse(json, out var message))
        {
            return;
        }

        if (message.Type == TournamentMessageTypes.Bye)
        {
            await DisconnectAsync();
            await MarkClosedAsync(tournamentId);
            return;
        }

        int? conflictTable = null;
        Tournament? toSend = null;
        Tournament? toPublish = null;
        await _gate.WaitAsync();
        try
        {
            var tournament = await _store.GetAsync(tournamentId);
            if (tournament?.Online is not { Closed: false } link)
            {
                return;
            }

            if (link.IsHost)
            {
                (var changed, conflictTable) = await HandleAsOrganizerAsync(tournament, link, message);
                toPublish = changed ? tournament : null;
            }
            else if (message.Type == TournamentMessageTypes.State)
            {
                message.State!.ApplyTo(tournament);
                ClearAcknowledgedReport(tournament, link);
                await _store.SaveAsync(tournament);
                toSend = tournament;
            }
        }
        finally
        {
            _gate.Release();
        }

        if (toPublish is not null)
        {
            await PublishAsync(toPublish);
        }

        if (toSend is not null)
        {
            await SendJoinIfNeededAsync(toSend, onConnect: false);
            if (toSend.Online?.PendingReport is { } pending && toSend.Online.Tables.All(t => t.Table != pending.Table || !t.By.Contains(pending.PlayerId)))
            {
                await SendPendingReportAsync(toSend);
            }
        }

        if (conflictTable is { } table && Conflict is { } conflict)
        {
            await conflict(tournamentId, table);
        }

        await RaiseChangedAsync(tournamentId);
    }

    /// <summary>Dice si ha cambiado el torneo y, si dos resultados no coinciden, en qué mesa.</summary>
    private async Task<(bool Changed, int? Conflict)> HandleAsOrganizerAsync(Tournament tournament, TournamentLink link, TournamentMessage message)
    {
        var from = message.From!;
        switch (message.Type)
        {
            case TournamentMessageTypes.Join:
                // A quien no se puede apuntar no se le contesta: si no, volvería a pedirlo con cada estado.
                if (!await SeatAsync(tournament, link, from, message))
                {
                    return (false, null);
                }

                await SaveWithoutPublishingAsync(tournament);
                return (true, null);

            case TournamentMessageTypes.Left:
                if (link.Seats.Remove(from, out var leaving) && !tournament.Started)
                {
                    tournament.Players.RemoveAll(p => p.Id == leaving);
                }

                await SaveWithoutPublishingAsync(tournament);
                return (true, null);

            case TournamentMessageTypes.Report:
                if (!link.Seats.TryGetValue(from, out var playerId))
                {
                    return (false, null);
                }

                var report = message.ToReport(playerId);
                var result = Receive(tournament, link, report);
                if (result == ReportResult.Ignored)
                {
                    return (false, null);
                }

                await SaveWithoutPublishingAsync(tournament);
                return (true, result == ReportResult.Conflict ? report.Table : null);

            default:
                return (false, null);
        }
    }

    private enum ReportResult
    {
        Ignored,
        Waiting,
        Recorded,
        Conflict,
    }

    /// <summary>
    /// Guarda lo que marca un jugador. Si su rival ya había marcado lo mismo, se apunta el resultado.
    /// Una mesa que ya tiene resultado no se toca: eso solo lo corrige el organizador.
    /// </summary>
    private static ReportResult Receive(Tournament tournament, TournamentLink link, TournamentReport report)
    {
        if (tournament.Finished || tournament.CurrentRound is not { } round || round.Number != report.Round)
        {
            return ReportResult.Ignored;
        }

        var pairing = round.Pairings.FirstOrDefault(p => p.Table == report.Table);
        if (pairing is null || pairing.IsBye || !pairing.Involves(report.PlayerId) || pairing.Result is not null)
        {
            return ReportResult.Ignored;
        }

        link.Reports.RemoveAll(r => r.Round == report.Round && r.Table == report.Table && r.PlayerId == report.PlayerId);
        link.Reports.Add(report);
        var other = link.Reports.FirstOrDefault(r => r.Round == report.Round && r.Table == report.Table && r.PlayerId != report.PlayerId);
        if (other is null)
        {
            return ReportResult.Waiting;
        }

        if (!other.SameResult(report))
        {
            return ReportResult.Conflict;
        }

        TournamentService.RecordResult(tournament, report.Round, report.Table, report.Outcome, report.ScoreA, report.ScoreB, ResultSource.Players, report.Extras);
        return ReportResult.Recorded;
    }

    /// <summary>
    /// Apunta al jugador que entra con su banda. Antes del sorteo, como jugador nuevo; después, solo si su banda
    /// ya estaba en el torneo (entró por QR o vuelve desde otro móvil).
    /// </summary>
    private async Task<bool> SeatAsync(Tournament tournament, TournamentLink link, string from, TournamentMessage message)
    {
        if (link.Seats.ContainsKey(from) && tournament.Started)
        {
            return false;
        }

        Models.Band band;
        try
        {
            band = await _exchange.ImportQrAsync(message.Band!);
        }
        catch (BandExchangeException)
        {
            return false;
        }

        var origin = TournamentService.OriginOf(band);
        var existing = tournament.Players.FirstOrDefault(p => p.BandOriginId == origin || p.BandId == band.Id);
        if (existing is not null && existing.Id == tournament.HostPlayerId)
        {
            // Esa banda la lleva la organización desde su móvil.
            return false;
        }

        if (existing is not null)
        {
            existing.BandName = band.Name;
            existing.FactionId = band.FactionId;
            existing.BandCost = band.Cost;
            existing.BandId = band.Id;
            foreach (var old in link.Seats.Where(s => s.Value == existing.Id).ToList())
            {
                link.Seats.Remove(old.Key);
            }

            link.Seats[from] = existing.Id;
            return true;
        }

        if (tournament.Started || tournament.Players.Count >= Tournament.MaxPlayers)
        {
            return false;
        }

        var name = TournamentService.CleanName(message.Name) ?? await _tournaments.SuggestPlayerNameAsync(band);
        var player = TournamentService.AddPlayer(tournament, band, name);
        link.Seats[from] = player.Id;
        return true;
    }

    private static void ClearAcknowledgedReport(Tournament tournament, TournamentLink link)
    {
        if (link.PendingReport is not { } pending)
        {
            return;
        }

        var round = tournament.Rounds.FirstOrDefault(r => r.Number == pending.Round);
        var pairing = round?.Pairings.FirstOrDefault(p => p.Table == pending.Table);
        if (round is null || pairing?.Result is not null || tournament.CurrentRound?.Number != pending.Round || tournament.Finished)
        {
            link.PendingReport = null;
        }
    }

    private async Task SendJoinIfNeededAsync(Tournament copy, bool onConnect)
    {
        if (copy.Online is not { IsHost: false, Closed: false, PlayerId: null, BandId: { } bandId } link
            || (link.WasSeated && !onConnect)
            || Status != RelayStatus.Online)
        {
            return;
        }

        try
        {
            var payload = await _exchange.ExportQrAsync(bandId);
            var name = (await _profiles.GetAsync()).DisplayName;
            await SendAsync(TournamentMessage.Join(payload.Text, name).Serialize());
        }
        catch (BandExchangeException)
        {
            // La banda ya no está o no cabe: el jugador lo ve en la página.
        }
    }

    private async Task SendPendingReportAsync(Tournament copy)
    {
        if (copy.Online is { IsHost: false, Closed: false, PendingReport: { } pending } && Status == RelayStatus.Online && _connectedId == copy.Id)
        {
            await SendAsync(TournamentMessage.Report(pending).Serialize());
        }
    }

    /// <summary>Tras cada guardado del organizador, el estado sale hacia los jugadores.</summary>
    private async Task PublishAsync(Tournament tournament)
    {
        if (tournament.Online is not { IsHost: true, Closed: false } || _connectedId != tournament.Id || Status != RelayStatus.Online)
        {
            return;
        }

        var json = TournamentMessage.StateOf(tournament).Serialize();
        if (System.Text.Encoding.UTF8.GetByteCount(json) <= RelayProtocol.MaxStateBytes)
        {
            await SendAsync(json);
        }
    }

    private async Task SendAsync(string json)
    {
        if (_ticket is not { } ticket)
        {
            return;
        }

        try
        {
            await _relay.SendAsync(ticket, json);
        }
        catch (RelayException)
        {
            // Sin conexión: al reconectar se manda el estado entero otra vez.
        }
    }

    private async Task MarkClosedAsync(Guid tournamentId)
    {
        await _gate.WaitAsync();
        try
        {
            if (await _store.GetAsync(tournamentId) is { Online: { } link } tournament)
            {
                link.Closed = true;
                link.PendingReport = null;
                await _store.SaveAsync(tournament);
            }
        }
        finally
        {
            _gate.Release();
        }

        if (_connectedId == tournamentId)
        {
            await DisconnectAsync();
        }

        await RaiseChangedAsync(tournamentId);
    }

    private async Task SetStatusAsync(RelayStatus status)
    {
        Status = status;
        if (_connectedId is { } id)
        {
            await RaiseChangedAsync(id);
        }
    }

    private async Task RaiseChangedAsync(Guid tournamentId)
    {
        if (Changed is { } changed)
        {
            await changed(tournamentId);
        }
    }

    private async Task<Tournament> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await _store.GetAsync(id, cancellationToken) ?? throw new TournamentException("El torneo ya no existe.");
}
