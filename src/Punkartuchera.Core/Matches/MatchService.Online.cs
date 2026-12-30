using Punkartuchera.Core.Models;
using Punkartuchera.Core.Sharing;
using Punkartuchera.Relay.Contracts;
using static Punkartuchera.Core.Matches.MatchSync;

namespace Punkartuchera.Core.Matches;

// Partida en línea: conexión con el relé, mensajes del rival y envío de fotos.
public sealed partial class MatchService
{
    private async Task TryConnectAsync(CancellationToken cancellationToken)
    {
        if (Current?.Ticket is not { } ticket)
        {
            return;
        }

        await OnStatusAsync(RelayStatus.Connecting);
        try
        {
            await relay.ConnectAsync(ticket, OnMessageAsync, OnStatusAsync, cancellationToken);
        }
        catch (RelayRejectedException)
        {
            await MarkClosedByRivalAsync();
        }
        catch (RelayException)
        {
            await OnStatusAsync(RelayStatus.Offline);
        }
    }

    private async Task OnStatusAsync(RelayStatus status)
    {
        Connection = status;
        Notify();

        // Al conectar (o reconectar) se manda todo el estado: lo que se perdiera sin conexión queda al día.
        // El anfitrión sin rival no manda nada: espera a que el rival salude al entrar.
        if (status == RelayStatus.Online && Current is { } match && (match.HasRival || match.Mode == MatchMode.Guest))
        {
            await SendAsync(HelloMessage(match, reply: true), CancellationToken.None);
        }
    }

    private async Task OnMessageAsync(string json)
    {
        var message = MatchMessage.TryParse(json);
        if (message is null || Current is not { IsOnline: true })
        {
            return;
        }

        MatchMessage? answer = null;
        List<int>? missing = null;
        List<int> appeared = [];
        var bothReady = false;
        RelayTicket? turnAway = null;
        if (message.Type == MessageTypes.Photo && message.Need is { } need)
        {
            StartSendingPhotos(need);
            return;
        }

        await _gate.WaitAsync();
        try
        {
            var match = Current;
            if (match is null)
            {
                return;
            }

            switch (message.Type)
            {
                case MessageTypes.Hello:
                    if (IsAnotherBand(match, message.Band!))
                    {
                        // Al reabrir con un código nuevo ha entrado otra banda: no es esta partida.
                        turnAway = match.Ticket;
                        WrongRival = true;
                        match.ClosedByRival = true;
                        match.WaitingRejoin = false;
                        break;
                    }

                    if (!await ApplyRivalBandAsync(match, message.Band!))
                    {
                        return;
                    }

                    match.WaitingRejoin = false;

                    ApplyRound(match, message.Round, message.Stamp, message.Over);
                    appeared = ApplyRivalMembers(match, message.Members);
                    ApplyRivalCounters(match, message);
                    ApplyMission(match, message.Mission, message.MissionStamp);
                    bothReady = ApplyRivalReady(match, message.Ready, message.Stamp);
                    answer = message.Reply ? HelloMessage(match, reply: false) : null;
                    missing = await MissingRivalPhotosAsync(match, message.Pictures);
                    break;

                case MessageTypes.Photo:
                    if (!await ApplyRivalPhotoAsync(match, message))
                    {
                        return;
                    }

                    break;

                case MessageTypes.Status:
                    appeared = ApplyRivalMembers(match, message.Members);
                    ApplyRivalCounters(match, message);
                    break;

                case MessageTypes.Round:
                    if (ApplyRound(match, message.Round, message.Stamp, message.Over))
                    {
                        answer = StatusMessage(match);
                    }

                    break;

                case MessageTypes.Mission:
                    ApplyMission(match, message.Mission, message.MissionStamp);
                    break;

                case MessageTypes.Ready:
                    bothReady = ApplyRivalReady(match, message.Ready, message.Stamp);
                    break;

                case MessageTypes.Bye:
                    // Recién reabierta y sin saludo: el otro lado era otra partida y la ha rechazado.
                    WrongRival |= match.WaitingRejoin;
                    match.ClosedByRival = true;
                    match.WaitingRejoin = false;
                    break;
            }

            await SaveAsync(match, CancellationToken.None);
        }
        finally
        {
            _gate.Release();
        }

        if (turnAway is not null)
        {
            Connection = RelayStatus.Offline;
            try
            {
                await relay.LeaveAsync(turnAway, CancellationToken.None);
            }
            catch (RelayException)
            {
                // Si ya no existe la sala, el otro se queda solo igualmente.
            }

            await relay.DisconnectAsync();
            Notify();
            return;
        }

        if (message.Type == MessageTypes.Bye)
        {
            Connection = RelayStatus.Offline;
            await relay.DisconnectAsync();
        }

        Notify();
        foreach (var index in appeared)
        {
            RivalAppeared?.Invoke(index);
        }

        if (answer is not null)
        {
            await SendAsync(answer, CancellationToken.None);
        }

        if (bothReady && Current is { } current)
        {
            await SendAsync(RoundMessage(current), CancellationToken.None);
            await SendAsync(StatusMessage(current), CancellationToken.None);
        }

        if (missing is { Count: > 0 })
        {
            await SendAsync(new MatchMessage { Type = MessageTypes.Photo, Need = missing }, CancellationToken.None);
        }
    }

    /// <summary>Miembros del rival que dicen tener foto y aquí aún no la tienen.</summary>
    private async Task<List<int>?> MissingRivalPhotosAsync(ActiveMatch match, List<int>? pictures)
    {
        if (pictures is not { Count: > 0 } || match.RivalBandId is not { } rivalId
            || await bands.GetAsync(rivalId) is not { } rival)
        {
            return null;
        }

        return pictures
            .Distinct()
            .Where(i => i < match.Rival.Count
                && match.Rival[i].MemberId is { } id
                && rival.FindMember(id)?.Photo is not { Source: PhotoSource.Stored or PhotoSource.Official })
            .ToList();
    }

    /// <summary>Guarda en la banda rival la foto que manda el rival para uno de sus miembros.</summary>
    private async Task<bool> ApplyRivalPhotoAsync(ActiveMatch match, MatchMessage message)
    {
        if (match.RivalBandId is not { } rivalId || message.Index is not { } index
            || index >= match.Rival.Count || match.Rival[index].MemberId is not { } memberId)
        {
            return false;
        }

        byte[]? data = null;
        if (message.Image is { } image)
        {
            try
            {
                data = Convert.FromBase64String(image);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        if (!await exchange.SetRivalPhotoAsync(rivalId, memberId, message.Url, data, message.Mime))
        {
            return false;
        }

        RivalPhotosReceived++;
        return true;
    }

    /// <summary>
    /// Manda al rival las fotos que pide, de una en una y con pausa. Una petición nueva sustituye a la anterior.
    /// </summary>
    private void StartSendingPhotos(List<int> need)
    {
        _photoSending?.Cancel();
        var sending = new CancellationTokenSource();
        _photoSending = sending;
        _ = SendPhotosAsync(need, sending.Token);
    }

    private async Task SendPhotosAsync(List<int> need, CancellationToken cancellationToken)
    {
        try
        {
            if (Current is not { IsOnline: true } match || await bands.GetAsync(match.OwnBandId, cancellationToken) is not { } band)
            {
                return;
            }

            var first = true;
            foreach (var index in need.Distinct().Where(i => match.OwnPictures?.Contains(i) == true))
            {
                if (match != Current || Connection != RelayStatus.Online)
                {
                    return;
                }

                if (index >= match.Own.Count || match.Own[index].MemberId is not { } memberId
                    || await _photoMessages.CreateAsync(index, band.FindMember(memberId)?.Photo, cancellationToken) is not { } photo)
                {
                    continue;
                }

                if (!first && _photoPace > TimeSpan.Zero)
                {
                    await Task.Delay(_photoPace, cancellationToken);
                }

                first = false;
                await SendAsync(photo, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Llegó otra petición o se cerró la partida.
        }
    }

    /// <summary>Guarda la banda del rival como banda rival de solo lectura. Devuelve false si no se puede leer.</summary>
    /// <summary>La banda que llega no es la del rival que ya se conocía.</summary>
    private static bool IsAnotherBand(ActiveMatch match, string payload)
    {
        if (match.RivalSourceId is not { } known || payload == match.RivalPayload)
        {
            return false;
        }

        try
        {
            return BandQrCodec.Decode(payload).Id != known;
        }
        catch (BandExchangeException)
        {
            return false;
        }
    }

    private async Task<bool> ApplyRivalBandAsync(ActiveMatch match, string payload)
    {
        if (payload == match.RivalPayload && match.RivalBandId is not null)
        {
            return true;
        }

        Band rival;
        try
        {
            // Un rival no puede cambiar de banda a mitad de partida: así tampoco puede llenar
            // el móvil de bandas mandando una distinta en cada mensaje.
            var sourceId = BandQrCodec.Decode(payload).Id;
            if (match.RivalSourceId is { } known && known != sourceId)
            {
                return false;
            }

            rival = await exchange.ImportQrAsync(payload);
            match.RivalSourceId = sourceId;
        }
        catch (BandExchangeException)
        {
            return false;
        }

        var previous = match.Rival;
        match.RivalBandId = rival.Id;
        match.RivalBandName = rival.Name;
        match.RivalPayload = payload;
        match.Rival = MembersFrom(rival);

        // Si el rival reconecta con la misma banda, se conserva lo que ya se sabía de cada miembro.
        for (var i = 0; i < Math.Min(previous.Count, match.Rival.Count); i++)
        {
            match.Rival[i].Activated = previous[i].Activated;
            match.Rival[i].Down = previous[i].Down;
            match.Rival[i].Hidden = previous[i].Hidden;
        }

        return true;
    }

    private async Task SendAsync(MatchMessage message, CancellationToken cancellationToken)
    {
        if (Current is not { IsOnline: true, ClosedByRival: false, Ticket: { } ticket } || Connection != RelayStatus.Online)
        {
            // Sin conexión no se pierde nada: al volver se manda el estado completo.
            return;
        }

        try
        {
            await relay.SendAsync(ticket, MatchMessage.Serialize(message), cancellationToken);
        }
        catch (RelayRejectedException)
        {
            await MarkClosedByRivalAsync();
        }
        catch (RelayException)
        {
            // Fallo puntual de red: el siguiente "hello" al reconectar lo arregla.
        }
    }

    private async Task MarkClosedByRivalAsync()
    {
        if (Current is { } match)
        {
            match.ClosedByRival = true;
            match.WaitingRejoin = false;
            await SaveAsync(match, CancellationToken.None);
        }

        Connection = RelayStatus.Offline;
        await relay.DisconnectAsync();
        Notify();
    }
}
