using Punkartuchera.Core.Models;
using Punkartuchera.Core.Sharing;
using Punkartuchera.Core.Storage;
using Punkartuchera.Relay.Contracts;
using static Punkartuchera.Core.Matches.MatchSync;

namespace Punkartuchera.Core.Matches;

/// <summary>
/// Lleva la partida activa, local o en línea. En línea, cada móvil es dueño de su banda:
/// solo él marca a sus miembros y manda el estado al otro. La ronda pasa cuando los dos están listos
/// y la misión la puede cambiar cualquiera.
/// La partida se guarda en el dispositivo tras cada cambio, así sobrevive a recargar la página.
/// Puede haber varias guardadas: la de pantalla es <see cref="Current"/> y las demás esperan a que se retomen.
/// </summary>
/// <param name="shrinker">Reduce las fotos propias antes de mandarlas al rival; sin él se mandan tal cual si caben.</param>
/// <param name="photoPace">Pausa entre foto y foto, para no pasar del límite de mensajes por minuto del relé.</param>
public sealed partial class MatchService(
    ISavedMatchStore store,
    IMatchRelay relay,
    IBandRepository bands,
    BandExchangeService exchange,
    IPhotoStore photos,
    IPhotoShrinker? shrinker = null,
    TimeSpan? photoPace = null) : IMatchService, IAsyncDisposable
{
    private readonly MatchPhotoMessages _photoMessages = new(photos, shrinker);
    private readonly TimeSpan _photoPace = photoPace ?? TimeSpan.FromMilliseconds(300);
    private CancellationTokenSource? _photoSending;

    // Los mensajes del rival llegan cuando quieren; el semáforo hace que se apliquen de uno en uno
    // y nunca a la vez que un cambio hecho en la pantalla.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _restored;

    public bool SupportsOnlineMatches => relay.IsConfigured;

    public ActiveMatch? Current { get; private set; }

    public RelayStatus Connection { get; private set; } = RelayStatus.Offline;

    public int RivalPhotosReceived { get; private set; }

    public bool WrongRival { get; private set; }

    public event Action? Changed;

    public event Action<int>? RivalAppeared;

    public async Task<ActiveMatch?> RestoreAsync(CancellationToken cancellationToken = default)
    {
        if (_restored)
        {
            return Current;
        }

        _restored = true;
        if (await store.GetCurrentIdAsync(cancellationToken) is { } id)
        {
            await OpenAsync(await store.GetAsync(id, cancellationToken), cancellationToken);
        }

        return Current;
    }

    public async Task<IReadOnlyList<ActiveMatch>> GetSavedAsync(CancellationToken cancellationToken = default)
    {
        var all = await store.GetAllAsync(cancellationToken);
        return all
            .Select(m => m.Id == Current?.Id ? Current : m)
            .OrderByDescending(m => m.UpdatedAt)
            .ToList();
    }

    public async Task<ActiveMatch> ResumeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _restored = true;
        if (Current?.Id == id)
        {
            return Current;
        }

        var match = await store.GetAsync(id, cancellationToken)
            ?? throw new MatchException("Esa partida ya no está guardada.");
        await ParkCurrentAsync(cancellationToken);
        await OpenAsync(match, cancellationToken);
        await store.SetCurrentIdAsync(match.Id, cancellationToken);
        Notify();
        return match;
    }

    public async Task PauseAsync(CancellationToken cancellationToken = default)
    {
        await ParkCurrentAsync(cancellationToken);
        Notify();
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (Current?.Id == id)
        {
            await EndAsync(cancellationToken);
            return;
        }

        if (await store.GetAsync(id, cancellationToken) is not { } match)
        {
            return;
        }

        if (match.Ticket is { } ticket && !match.ClosedByRival && relay.IsConfigured)
        {
            try
            {
                await relay.LeaveAsync(ticket, cancellationToken);
            }
            catch (RelayException)
            {
                // Sin conexión: la partida caducará sola en el relé.
            }
        }

        await ForgetAsync(match, cancellationToken);
        Notify();
    }

    public async Task<ActiveMatch> StartLocalAsync(Guid ownBandId, Guid rivalBandId, CancellationToken cancellationToken = default)
    {
        var own = await GetBandAsync(ownBandId, cancellationToken);
        var rival = await GetBandAsync(rivalBandId, cancellationToken);
        await ParkCurrentAsync(cancellationToken);
        Current = new ActiveMatch
        {
            Mode = MatchMode.Local,
            OwnBandId = own.Id,
            OwnBandName = own.Name,
            RivalBandId = rival.Id,
            RivalBandName = rival.Name,
            Own = MembersFrom(own),
            Rival = MembersFrom(rival),
        };
        await SaveAndNotifyAsync(cancellationToken);
        return Current;
    }

    public async Task<ActiveMatch> CreateOnlineAsync(Guid ownBandId, CancellationToken cancellationToken = default)
    {
        var (band, payload) = await PrepareOwnBandAsync(ownBandId, cancellationToken);
        var ticket = await relay.CreateAsync(cancellationToken);
        return await StartOnlineAsync(MatchMode.Host, band, payload, ticket, cancellationToken);
    }

    public async Task<ActiveMatch> JoinOnlineAsync(string code, Guid ownBandId, CancellationToken cancellationToken = default)
    {
        if (!MatchCode.TryNormalize(code, out var normalized))
        {
            throw new MatchException($"Un código son {MatchCode.Length} letras y números. Revísalo.");
        }

        var (band, payload) = await PrepareOwnBandAsync(ownBandId, cancellationToken);
        var ticket = await relay.JoinAsync(normalized, cancellationToken)
            ?? throw new MatchException("No hay ninguna partida esperando con ese código. Puede que ya tenga rival o que haya caducado.");
        return await StartOnlineAsync(MatchMode.Guest, band, payload, ticket, cancellationToken);
    }

    public async Task<ActiveMatch> ReopenOnlineAsync(CancellationToken cancellationToken = default)
    {
        ClosedOnlineMatch();
        var ticket = await relay.CreateAsync(cancellationToken);
        return await ResumeOnlineAsync(MatchMode.Host, ticket, cancellationToken);
    }

    public async Task<ActiveMatch> RejoinOnlineAsync(string code, CancellationToken cancellationToken = default)
    {
        ClosedOnlineMatch();
        if (!MatchCode.TryNormalize(code, out var normalized))
        {
            throw new MatchException($"Un código son {MatchCode.Length} letras y números. Revísalo.");
        }

        var ticket = await relay.JoinAsync(normalized, cancellationToken)
            ?? throw new MatchException("No hay ninguna partida esperando con ese código. Puede que ya tenga rival o que haya caducado.");
        return await ResumeOnlineAsync(MatchMode.Guest, ticket, cancellationToken);
    }

    public async Task ReconnectAsync(CancellationToken cancellationToken = default)
    {
        if (Current is { IsOnline: true, ClosedByRival: false })
        {
            await relay.DisconnectAsync();
            await TryConnectAsync(cancellationToken);
        }
    }

    public async Task SetRoundAsync(int round, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = Current ?? throw new MatchException("No hay ninguna partida en marcha.");
            round = Math.Clamp(round, 1, ActiveMatch.MaxRound);
            if (round == match.Round && !match.Over)
            {
                return;
            }

            ChangeRound(match, round);
            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
        await SendAsync(RoundMessage(Current!), cancellationToken);
        await SendAsync(StatusMessage(Current!), cancellationToken);
    }

    public async Task RequestRoundAsync(int round, CancellationToken cancellationToken = default)
    {
        bool changed;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = Current ?? throw new MatchException("No hay ninguna partida en marcha.");
            round = Math.Clamp(round, 1, ActiveMatch.MaxRound);
            if (round == match.Round && !match.Over)
            {
                return;
            }

            // Sin rival al otro lado (partida local, aún no ha entrado o ya se fue) no hay a quién esperar.
            changed = !match.IsOnline || !match.HasRival || match.ClosedByRival || match.RivalReady == round;
            if (changed)
            {
                ChangeRound(match, round);
            }
            else
            {
                match.OwnReady = round;
            }

            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
        if (changed)
        {
            await SendAsync(RoundMessage(Current!), cancellationToken);
            await SendAsync(StatusMessage(Current!), cancellationToken);
        }
        else
        {
            await SendAsync(ReadyMessage(Current!), cancellationToken);
        }
    }

    public async Task CancelReadyAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = Current ?? throw new MatchException("No hay ninguna partida en marcha.");
            if (match.OwnReady is null)
            {
                return;
            }

            match.OwnReady = null;
            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
        await SendAsync(ReadyMessage(Current!), cancellationToken);
    }

    public async Task FinishAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = Current ?? throw new MatchException("No hay ninguna partida en marcha.");
            if (match.Over)
            {
                return;
            }

            match.Over = true;
            match.RoundStamp = Math.Min(match.RoundStamp + 1, ActiveMatch.MaxRoundStamp);
            ClearReady(match);
            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
        await SendAsync(RoundMessage(Current!), cancellationToken);
    }

    public Task SetScoreAsync(MatchSide side, int score, CancellationToken cancellationToken = default) =>
        ChangeSideAsync(side, match =>
        {
            score = Math.Clamp(score, 0, ActiveMatch.MaxCount);
            if (side == MatchSide.Own)
            {
                match.OwnScore = score;
            }
            else
            {
                match.RivalScore = score;
            }
        }, cancellationToken);

    public Task SetCountersAsync(MatchSide side, IReadOnlyDictionary<string, int> values, CancellationToken cancellationToken = default) =>
        ChangeSideAsync(side, match =>
        {
            var counters = match.CountersOf(side);
            foreach (var (key, value) in values)
            {
                if (key.Length is 0 or > MatchMessage.MaxCounterKey
                    || (!counters.ContainsKey(key) && counters.Count >= MatchMessage.MaxCounters))
                {
                    continue;
                }

                counters[key] = Math.Clamp(value, 0, ActiveMatch.MaxCount);
            }
        }, cancellationToken);

    /// <summary>Cambio en lo que es de un bando (marcador, contadores). En línea, el del rival lo lleva él.</summary>
    private async Task ChangeSideAsync(MatchSide side, Action<ActiveMatch> change, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = Current ?? throw new MatchException("No hay ninguna partida en marcha.");
            if (side == MatchSide.Rival && match.IsOnline)
            {
                throw new MatchException("Lo del rival lo apunta él desde su móvil.");
            }

            change(match);
            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
        if (side == MatchSide.Own)
        {
            await SendAsync(StatusMessage(Current!), cancellationToken);
        }
    }

    public async Task SetMemberAsync(MatchSide side, int index, bool? activated = null, bool? down = null, bool? hidden = null, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = Current ?? throw new MatchException("No hay ninguna partida en marcha.");
            if (side == MatchSide.Rival && match.IsOnline)
            {
                throw new MatchException("A los del rival los marca él desde su móvil.");
            }

            var members = match.MembersOf(side);
            if (index < 0 || index >= members.Count)
            {
                return;
            }

            members[index].Activated = activated ?? members[index].Activated;
            members[index].Down = down ?? members[index].Down;

            // Solo se infiltra antes de que empiece el Turno 2; salir se puede en cualquier momento.
            if (hidden is { } infiltrated && (!infiltrated || match.Round == 1))
            {
                members[index].Hidden = infiltrated;
                if (infiltrated)
                {
                    members[index].Activated = false;
                }
            }

            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
        await SendAsync(StatusMessage(Current!), cancellationToken);
    }

    public async Task EndAsync(CancellationToken cancellationToken = default)
    {
        var match = await LeaveAsync(cancellationToken);
        if (match is not null)
        {
            await ForgetAsync(match, cancellationToken);
        }

        Notify();
    }

    public async Task<ActiveMatch?> EndKeepingAsync(CancellationToken cancellationToken = default)
    {
        var match = await LeaveAsync(cancellationToken);
        if (match is not null)
        {
            await store.DeleteAsync(match.Id, cancellationToken);
        }

        Notify();
        return match;
    }

    public Task SetCampaignAsync(MatchCampaign? campaign, CancellationToken cancellationToken = default) =>
        ChangeLocalAsync(match => match.Campaign = campaign, cancellationToken);

    public Task SetCarryAsync(MatchSide side, int index, Campaigns.MemberCarry? carry, CancellationToken cancellationToken = default) =>
        ChangeLocalAsync(match =>
        {
            var key = ActiveMatch.CarryKey(side, index);
            carry?.Tidy();
            // Una ficha vacía se queda: así al guardar se sabe que se limpió en la partida.
            if (carry is null)
            {
                match.Carry.Remove(key);
            }
            else
            {
                match.Carry[key] = carry;
            }
        }, cancellationToken);

    public Task SetCarriesAsync(IReadOnlyDictionary<string, Campaigns.MemberCarry> carries, CancellationToken cancellationToken = default) =>
        ChangeLocalAsync(match =>
        {
            match.Carry = carries.ToDictionary(c => c.Key, c => c.Value.Copy());
            foreach (var side in new[] { MatchSide.Own, MatchSide.Rival })
            {
                var members = match.MembersOf(side);
                for (var i = 0; i < members.Count; i++)
                {
                    if (match.CarryOf(side, i) is { Dead: true })
                    {
                        members[i].Down = true;
                    }
                }
            }
        }, cancellationToken);

    /// <summary>Quita la partida de pantalla y, si es en línea, la cierra en el relé.</summary>
    private async Task<ActiveMatch?> LeaveAsync(CancellationToken cancellationToken)
    {
        var match = Current;
        if (match?.Ticket is { } ticket && !match.ClosedByRival)
        {
            try
            {
                await relay.LeaveAsync(ticket, cancellationToken);
            }
            catch (RelayException)
            {
                // Sin conexión: la partida caducará sola en el relé.
            }
        }

        await relay.DisconnectAsync();
        Current = null;
        Connection = RelayStatus.Offline;
        await store.SetCurrentIdAsync(null, cancellationToken);
        return match;
    }

    public Task SetMapAsync(MatchMap? map, CancellationToken cancellationToken = default) =>
        ChangeLocalAsync(match => match.Map = map, cancellationToken);

    public Task SetMissionAsync(string? missionId, CancellationToken cancellationToken = default) =>
        ChangeMissionAsync(missionId, starting: false, cancellationToken);

    public Task SetStartingMissionAsync(string missionId, CancellationToken cancellationToken = default) =>
        ChangeMissionAsync(missionId, starting: true, cancellationToken);

    private async Task ChangeMissionAsync(string? missionId, bool starting, CancellationToken cancellationToken)
    {
        if (missionId is not null && Missions.MissionCatalog.Find(missionId) is null)
        {
            throw new MatchException("Esa misión no existe.");
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = Current ?? throw new MatchException("No hay ninguna partida en marcha.");
            if (starting && match.Mode == MatchMode.Guest)
            {
                // Lo que elige el rival al entrar solo vale si el anfitrión no eligió nada: reloj 0.
                match.MissionId ??= missionId;
            }
            else
            {
                match.MissionId = missionId;
                match.MissionStamp = Math.Min(match.MissionStamp + 1, ActiveMatch.MaxRoundStamp);
            }

            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
        await SendAsync(MissionMessage(Current!), cancellationToken);
    }

    public Task SetNotesAsync(string? notes, CancellationToken cancellationToken = default) =>
        ChangeLocalAsync(match =>
        {
            notes = notes?.TrimEnd();
            match.Notes = string.IsNullOrEmpty(notes) ? null : notes[..Math.Min(notes.Length, ActiveMatch.MaxNotes)];
        }, cancellationToken);

    public Task SetCreatureWoundsAsync(string key, int wounds, CancellationToken cancellationToken = default) =>
        ChangeLocalAsync(match =>
        {
            if (wounds <= 0)
            {
                match.CreatureWounds.Remove(key);
            }
            else
            {
                match.CreatureWounds[key] = Math.Min(wounds, ActiveMatch.MaxCount);
            }
        }, cancellationToken);

    public async Task<string> AddPhotoAsync(byte[] jpeg, CancellationToken cancellationToken = default)
    {
        if (Current is not { } current)
        {
            throw new MatchException("No hay ninguna partida en marcha.");
        }

        if (current.Photos.Count >= ActiveMatch.MaxPhotos)
        {
            throw new MatchException($"Caben {ActiveMatch.MaxPhotos} fotos por partida. Borra alguna antes de hacer otra.");
        }

        var key = await photos.SaveAsync(jpeg, "image/jpeg", cancellationToken);
        await ChangeLocalAsync(match => match.Photos.Add(new MatchPhoto { Key = key, Round = match.Round }), cancellationToken);
        return key;
    }

    public async Task RemovePhotoAsync(string key, CancellationToken cancellationToken = default)
    {
        await ChangeLocalAsync(match => match.Photos.RemoveAll(p => p.Key == key), cancellationToken);
        await photos.DeleteAsync(key, cancellationToken);
    }

    /// <summary>Cambio que solo es de este dispositivo (mapa, fotos, notas): no se manda al rival.</summary>
    private async Task ChangeLocalAsync(Action<ActiveMatch> change, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = Current ?? throw new MatchException("No hay ninguna partida en marcha.");
            change(match);
            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
    }

    public async ValueTask DisposeAsync()
    {
        _photoSending?.Cancel();
        await relay.DisconnectAsync();
        _gate.Dispose();
    }

    private ActiveMatch ClosedOnlineMatch()
    {
        if (!relay.IsConfigured)
        {
            throw new MatchException("Esta versión de la app no tiene partidas en línea.");
        }

        return Current is { IsOnline: true, ClosedByRival: true } match
            ? match
            : throw new MatchException("Solo se puede reabrir una partida en línea que ya se haya cerrado.");
    }

    /// <summary>
    /// La partida cerrada sigue en otra sala tal como estaba. Al saludarse, cada móvil manda en lo suyo
    /// y la ronda y la misión se quedan con el cambio más reciente, como al volver a tener conexión.
    /// </summary>
    private async Task<ActiveMatch> ResumeOnlineAsync(MatchMode mode, RelayTicket ticket, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var match = ClosedOnlineMatch();
            match.Mode = mode;
            match.Ticket = ticket;
            match.ClosedByRival = false;
            match.WaitingRejoin = true;
            match.OwnReady = null;
            match.RivalReady = null;
            WrongRival = false;
            await SaveAsync(match, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Notify();
        await TryConnectAsync(cancellationToken);
        return Current!;
    }

    private async Task<ActiveMatch> StartOnlineAsync(MatchMode mode, Band band, string payload, RelayTicket ticket, CancellationToken cancellationToken)
    {
        await ParkCurrentAsync(cancellationToken);
        Current = new ActiveMatch
        {
            Mode = mode,
            OwnBandId = band.Id,
            OwnBandName = band.Name,
            Own = MembersFrom(band),
            OwnPictures = PicturesOf(band),
            Ticket = ticket,
            OwnPayload = payload,
        };
        await SaveAndNotifyAsync(cancellationToken);
        await TryConnectAsync(cancellationToken);
        return Current;
    }

    private async Task<(Band Band, string Payload)> PrepareOwnBandAsync(Guid bandId, CancellationToken cancellationToken)
    {
        if (!relay.IsConfigured)
        {
            throw new MatchException("Esta versión de la app no tiene partidas en línea.");
        }

        var band = await GetBandAsync(bandId, cancellationToken);
        if (band.IsReadOnly)
        {
            throw new MatchException("Para jugar en línea elige una banda tuya, no la de un rival.");
        }

        if (band.Members.Count == 0)
        {
            throw new MatchException("Esa banda no tiene a nadie. Recluta antes de salir a pegarte.");
        }

        if (band.Members.Count > MatchMessage.MaxMembers)
        {
            throw new MatchException($"Una banda en línea puede tener como mucho {MatchMessage.MaxMembers} miembros.");
        }

        try
        {
            // El mismo formato que el QR: sin balas y sin notas de la banda. Las fotos van aparte, de una en una.
            var payload = await exchange.ExportQrAsync(bandId, cancellationToken);
            return (band, payload.Text);
        }
        catch (BandExchangeException ex)
        {
            throw new MatchException(ex.Message);
        }
    }

    /// <summary>
    /// Deja la partida de pantalla guardada para luego. Si era en línea, se desconecta del relé
    /// sin cerrarla: al retomarla vuelve a conectar, si el relé aún la guarda.
    /// </summary>
    private async Task ParkCurrentAsync(CancellationToken cancellationToken)
    {
        if (Current is not { } match)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await SaveAsync(match, cancellationToken);
            Current = null;
            await store.SetCurrentIdAsync(null, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        Connection = RelayStatus.Offline;
        await relay.DisconnectAsync();
    }

    /// <summary>Pone en pantalla una partida guardada y, si es en línea, vuelve a conectar.</summary>
    private async Task OpenAsync(ActiveMatch? match, CancellationToken cancellationToken)
    {
        Current = match;
        if (match is null)
        {
            return;
        }

        // Partidas guardadas antes del límite de seis rondas.
        match.Round = Math.Clamp(match.Round, 1, ActiveMatch.MaxRound);
        if (match is { IsOnline: true, ClosedByRival: false } && relay.IsConfigured)
        {
            await TryConnectAsync(cancellationToken);
        }
    }

    /// <summary>Borra la partida del dispositivo con sus fotos.</summary>
    private async Task ForgetAsync(ActiveMatch match, CancellationToken cancellationToken)
    {
        foreach (var photo in match.Photos)
        {
            await photos.DeleteAsync(photo.Key, cancellationToken);
        }

        await store.DeleteAsync(match.Id, cancellationToken);
    }

    private Task SaveAsync(ActiveMatch match, CancellationToken cancellationToken)
    {
        match.UpdatedAt = DateTimeOffset.UtcNow;
        return store.SaveAsync(match, cancellationToken);
    }

    private async Task<Band> GetBandAsync(Guid id, CancellationToken cancellationToken) =>
        await bands.GetAsync(id, cancellationToken) ?? throw new MatchException("Esa banda ya no existe.");

    private async Task SaveAndNotifyAsync(CancellationToken cancellationToken)
    {
        await SaveAsync(Current!, cancellationToken);
        await store.SetCurrentIdAsync(Current!.Id, cancellationToken);
        Notify();
    }

    private void Notify() => Changed?.Invoke();
}
