using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using Punkartuchera.Core.Matches;
using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.UI.Services;

/// <summary>
/// Cliente del relé: peticiones HTTP para crear, entrar y salir, y un WebSocket por partida
/// para mandar y recibir. La llave del jugador viaja como segundo subprotocolo del WebSocket,
/// porque el navegador no deja poner cabeceras al abrirlo. Sirve para partidas y, con otras rutas, para torneos.
/// </summary>
public class WebSocketMatchRelay(HttpClient http, RelayRoutes routes, RelayTimings timings) : IMatchRelay, IAsyncDisposable
{
    private Session? _session;

    public WebSocketMatchRelay(HttpClient http)
        : this(http, RelayRoutes.Matches, RelayTimings.Default)
    {
    }

    public WebSocketMatchRelay(HttpClient http, RelayTimings timings)
        : this(http, RelayRoutes.Matches, timings)
    {
    }

    public bool IsConfigured => http.BaseAddress is not null;

    public async Task<RelayTicket> CreateAsync(CancellationToken cancellationToken = default)
    {
        using var response = await PostAsync(routes.CreatePath, null, cancellationToken);
        return await ReadAsync(response, cancellationToken);
    }

    public async Task<RelayTicket?> JoinAsync(string code, CancellationToken cancellationToken = default)
    {
        using var response = await PostAsync(routes.JoinPath(code), null, cancellationToken);
        return response.StatusCode == HttpStatusCode.NotFound ? null : await ReadAsync(response, cancellationToken);
    }

    public async Task ConnectAsync(RelayTicket ticket, Func<string, Task> onMessage, Func<RelayStatus, Task> onStatus, CancellationToken cancellationToken = default)
    {
        await DisconnectAsync();
        var session = new Session(SocketUri(ticket.Code), ticket.Token, timings, routes.MaxIncomingBytes, onMessage, onStatus);
        await session.OpenAsync(cancellationToken);
        _session = session;
        session.Start();
        await onStatus(RelayStatus.Online);
    }

    public async Task<bool> SendAsync(RelayTicket ticket, string message, CancellationToken cancellationToken = default)
    {
        if (_session is not { } session)
        {
            throw new RelayException("No hay conexión con el relé.");
        }

        await session.SendAsync(message, cancellationToken);
        return true;
    }

    public async Task LeaveAsync(RelayTicket ticket, CancellationToken cancellationToken = default)
    {
        using var response = await PostAsync(routes.LeavePath(ticket.Code), ticket, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            EnsureSuccess(response);
        }
    }

    public async Task DisconnectAsync()
    {
        var session = _session;
        _session = null;
        if (session is not null)
        {
            await session.DisposeAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>La misma dirección del relé, con ws:// o wss://.</summary>
    private Uri SocketUri(string code)
    {
        var builder = new UriBuilder(new Uri(http.BaseAddress!, routes.ConnectPath(code)));
        builder.Scheme = builder.Scheme == Uri.UriSchemeHttps ? "wss" : "ws";
        return builder.Uri;
    }

    private async Task<HttpResponseMessage> PostAsync(string path, RelayTicket? ticket, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (ticket is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ticket.Token);
        }

        try
        {
            return await http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new RelayException("No hay conexión con el relé. ¿Tienes internet?", ex);
        }
    }

    private static async Task<RelayTicket> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        EnsureSuccess(response);
        return await response.Content.ReadFromJsonAsync(RelayJsonContext.Default.RelayTicket, cancellationToken)
            ?? throw new RelayException("El relé ha respondido algo raro.");
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
                throw new RelayRejectedException();
            case HttpStatusCode.TooManyRequests:
                throw new RelayException("Demasiadas peticiones seguidas. Espera un minuto.");
            case HttpStatusCode.ServiceUnavailable:
                throw new RelayException("El relé está a tope. Prueba otra vez en un rato.");
            case >= HttpStatusCode.BadRequest:
                throw new RelayException($"El relé ha fallado ({(int)response.StatusCode}). Prueba otra vez en un rato.");
        }
    }

    /// <summary>
    /// Una conexión con el relé y sus reconexiones. Se descarta entera al desconectar,
    /// así una reconexión que llegue tarde no resucita una partida ya aparcada.
    /// </summary>
    private sealed class Session(Uri uri, string token, RelayTimings timings, int maxBytes, Func<string, Task> onMessage, Func<RelayStatus, Task> onStatus) : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private ClientWebSocket? _socket;
        private DateTimeOffset _lastReceived;

        /// <summary>Abre el WebSocket y espera el "ready" del relé.</summary>
        /// <exception cref="RelayRejectedException">Si el relé ya no reconoce la llave.</exception>
        public async Task OpenAsync(CancellationToken cancellationToken)
        {
            var socket = new ClientWebSocket();
            socket.Options.AddSubProtocol(RelayProtocol.SubProtocol);
            socket.Options.AddSubProtocol(token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
            timeout.CancelAfter(timings.ReadyTimeout);
            try
            {
                await socket.ConnectAsync(uri, timeout.Token);
                var first = await ReceiveAsync(socket, maxBytes, timeout.Token);
                if (first is null)
                {
                    throw socket.CloseStatus is { } status && IsFinal(status)
                        ? new RelayRejectedException()
                        : new RelayException("El relé ha cerrado la conexión.");
                }

                if (first != RelayProtocol.Ready)
                {
                    throw new RelayException("El relé ha respondido algo raro.");
                }
            }
            catch (WebSocketException ex)
            {
                socket.Dispose();
                throw new RelayException("No se puede conectar con el relé.", ex);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                socket.Dispose();
                throw new RelayException("El relé no contesta.", ex);
            }
            catch
            {
                socket.Dispose();
                throw;
            }

            _lastReceived = DateTimeOffset.UtcNow;
            _socket = socket;
        }

        public void Start()
        {
            _ = RunAsync();
            _ = HeartbeatAsync();
        }

        public async Task SendAsync(string message, CancellationToken cancellationToken)
        {
            if (_socket is not { State: WebSocketState.Open } socket)
            {
                throw new RelayException("No hay conexión con el relé.");
            }

            await _sendLock.WaitAsync(cancellationToken);
            try
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
            }
            catch (WebSocketException ex)
            {
                throw new RelayException("Se ha cortado la conexión con el relé.", ex);
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_stop.IsCancellationRequested)
            {
                return;
            }

            _stop.Cancel();
            if (_socket is { State: WebSocketState.Open } socket)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
                }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
                {
                    // Se cierra igualmente al liberarlo.
                }
            }

            // Los bucles no se esperan: esto se puede llamar desde un mensaje que entregan ellos mismos.
            // Al cancelar terminan solos.
            _socket?.Dispose();
        }

        private async Task RunAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                var socket = _socket!;
                try
                {
                    while (await ReceiveAsync(socket, maxBytes, _stop.Token) is { } message)
                    {
                        _lastReceived = DateTimeOffset.UtcNow;
                        if (message != RelayProtocol.Pong)
                        {
                            await DeliverAsync(message);
                        }
                    }
                }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
                {
                    // Cortada o desconectada a propósito: se decide abajo.
                }

                if (_stop.IsCancellationRequested)
                {
                    return;
                }

                // Partida cerrada o caducada, u otra pestaña con la misma partida: no se reintenta.
                if (socket.CloseStatus is { } status && IsFinal(status))
                {
                    await onStatus(RelayStatus.Offline);
                    return;
                }

                await onStatus(RelayStatus.Reconnecting);
                if (!await ReconnectAsync())
                {
                    return;
                }
            }
        }

        private async Task<bool> ReconnectAsync()
        {
            var started = DateTimeOffset.UtcNow;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await Task.Delay(timings.RetryDelays[Math.Min(attempt, timings.RetryDelays.Count - 1)], _stop.Token);
                    var previous = _socket;
                    await OpenAsync(_stop.Token);
                    previous?.Dispose();
                    await onStatus(RelayStatus.Online);
                    return true;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
                catch (RelayRejectedException)
                {
                    await onStatus(RelayStatus.Offline);
                    return false;
                }
                catch (RelayException) when (DateTimeOffset.UtcNow - started < timings.GiveUpAfter)
                {
                    // Sin red todavía: se vuelve a probar.
                }
                catch (RelayException)
                {
                    await onStatus(RelayStatus.Offline);
                    return false;
                }
            }
        }

        private async Task HeartbeatAsync()
        {
            using var timer = new PeriodicTimer(timings.PingEvery);
            try
            {
                while (await timer.WaitForNextTickAsync(_stop.Token))
                {
                    if (_socket is not { State: WebSocketState.Open } socket)
                    {
                        continue;
                    }

                    if (DateTimeOffset.UtcNow - _lastReceived > timings.DeadAfter)
                    {
                        // La red se ha ido sin avisar: al abortar, el bucle de recepción reconecta.
                        socket.Abort();
                        continue;
                    }

                    try
                    {
                        await SendAsync(RelayProtocol.Ping, _stop.Token);
                    }
                    catch (RelayException)
                    {
                        // Lo detecta el bucle de recepción.
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Desconectado.
            }
        }

        private async Task DeliverAsync(string message)
        {
            try
            {
                await onMessage(message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Un mensaje que no se puede aplicar no corta la conexión.
            }
        }

        private static bool IsFinal(WebSocketCloseStatus status) =>
            (int)status is RelayProtocol.CloseRejected or RelayProtocol.CloseEnded or RelayProtocol.CloseReplaced;

        /// <summary>Un mensaje de texto completo, o null si el relé ha cerrado.</summary>
        private static async Task<string?> ReceiveAsync(ClientWebSocket socket, int maxBytes, CancellationToken cancellationToken)
        {
            var buffer = new byte[4 * 1024];
            using var message = new MemoryStream();
            while (true)
            {
                var result = await socket.ReceiveAsync(buffer, cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return null;
                }

                message.Write(buffer, 0, result.Count);
                if (message.Length > 4 * maxBytes)
                {
                    throw new WebSocketException("Mensaje demasiado grande.");
                }

                if (result.EndOfMessage)
                {
                    return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                }
            }
        }
    }
}

/// <summary>Cliente del relé para torneos: lo mismo que el de partidas, con las rutas de torneo.</summary>
public sealed class WebSocketTournamentRelay(HttpClient http) : WebSocketMatchRelay(http, RelayRoutes.Tournaments, RelayTimings.Default), ITournamentRelay;

/// <summary>Tiempos de la conexión con el relé.</summary>
/// <param name="PingEvery">Cada cuánto se manda el latido. Sin él, algunas redes móviles cortan la conexión en silencio.</param>
/// <param name="DeadAfter">Si no llega nada (ni el pong) en este tiempo, la conexión se da por muerta y se reconecta.</param>
/// <param name="RetryDelays">Espera entre reintentos; el último se repite.</param>
/// <param name="GiveUpAfter">Tiempo reintentando antes de rendirse.</param>
/// <param name="ReadyTimeout">Tiempo máximo para abrir la conexión y recibir el "ready".</param>
public sealed record RelayTimings(
    TimeSpan PingEvery,
    TimeSpan DeadAfter,
    IReadOnlyList<TimeSpan> RetryDelays,
    TimeSpan GiveUpAfter,
    TimeSpan ReadyTimeout)
{
    public static RelayTimings Default { get; } = new(
        TimeSpan.FromSeconds(25),
        TimeSpan.FromSeconds(70),
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)],
        TimeSpan.FromMinutes(10),
        TimeSpan.FromSeconds(15));
}
