using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Punkartuchera.Core.Matches;
using Punkartuchera.Relay.Contracts;
using Punkartuchera.UI.Services;

namespace Punkartuchera.UI.Tests;

/// <summary>
/// El cliente contra un relé de pruebas en Kestrel que se porta como el de Cloudflare:
/// llave en el subprotocolo, "ready" al aceptar, "pong" al latido y códigos de cierre propios.
/// </summary>
[SuppressMessage("Reliability", "CA1001", Justification = "xUnit los libera en IAsyncLifetime.DisposeAsync.")]
public sealed class WebSocketMatchRelayTests : IAsyncLifetime
{
    private const string GoodToken = "llave-buena";

    private static readonly RelayTimings Fast = new(
        PingEvery: TimeSpan.FromMilliseconds(100),
        DeadAfter: TimeSpan.FromSeconds(5),
        RetryDelays: [TimeSpan.Zero, TimeSpan.FromMilliseconds(50)],
        GiveUpAfter: TimeSpan.FromSeconds(1),
        ReadyTimeout: TimeSpan.FromSeconds(5));

    private readonly Channel<string> _received = Channel.CreateUnbounded<string>();
    private readonly ConcurrentQueue<WebSocket> _sockets = new();
    private readonly Channel<string> _messages = Channel.CreateUnbounded<string>();
    private readonly Channel<RelayStatus> _statuses = Channel.CreateUnbounded<RelayStatus>();
    private WebApplication _app = null!;
    private WebSocketMatchRelay _relay = null!;
    private volatile bool _down;
    private int _connections;

    private static RelayTicket Ticket(string token = GoodToken) => new("K7Q2XM", "jugador", token, IsHost: true, DateTimeOffset.UtcNow.AddHours(1));

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        _app = builder.Build();
        _app.UseWebSockets();
        _app.Map("/api/partidas/{code}/conexion", HandleAsync);
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _relay = new WebSocketMatchRelay(new HttpClient { BaseAddress = new Uri(address + "/") }, Fast);
    }

    public async Task DisposeAsync()
    {
        await _relay.DisposeAsync();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Connects_sends_and_receives()
    {
        await ConnectAsync();
        Assert.Equal(RelayStatus.Online, await NextStatusAsync());

        Assert.True(await _relay.SendAsync(Ticket(), """{"type":"status"}"""));
        Assert.Equal("""{"type":"status"}""", await NextAsync(_received, ignorePing: true));

        await ServerSendAsync("""{"type":"hello"}""");
        Assert.Equal("""{"type":"hello"}""", await NextAsync(_messages));
    }

    [Fact]
    public async Task Sends_heartbeat_and_does_not_pass_pong_to_the_match()
    {
        await ConnectAsync();
        Assert.Equal(RelayProtocol.Ping, await NextAsync(_received));

        await ServerSendAsync("""{"type":"status"}""");
        Assert.Equal("""{"type":"status"}""", await NextAsync(_messages));
    }

    [Fact]
    public async Task Unknown_key_is_reported_as_closed_match()
    {
        await Assert.ThrowsAsync<RelayRejectedException>(() => _relay.ConnectAsync(Ticket("otra"), OnMessageAsync, OnStatusAsync));
    }

    [Fact]
    public async Task Relay_that_does_not_answer_is_a_network_error()
    {
        _down = true;
        var error = await Assert.ThrowsAsync<RelayException>(() => _relay.ConnectAsync(Ticket(), OnMessageAsync, OnStatusAsync));
        Assert.IsNotType<RelayRejectedException>(error);
    }

    [Fact]
    public async Task Reconnects_when_the_connection_drops()
    {
        await ConnectAsync();
        Assert.Equal(RelayStatus.Online, await NextStatusAsync());

        Assert.True(_sockets.TryDequeue(out var socket));
        socket.Abort();

        Assert.Equal(RelayStatus.Reconnecting, await NextStatusAsync());
        Assert.Equal(RelayStatus.Online, await NextStatusAsync());
        Assert.Equal(2, _connections);
    }

    [Fact]
    public async Task Gives_up_when_the_relay_stays_down()
    {
        await ConnectAsync();
        Assert.Equal(RelayStatus.Online, await NextStatusAsync());

        _down = true;
        Assert.True(_sockets.TryDequeue(out var socket));
        socket.Abort();

        Assert.Equal(RelayStatus.Reconnecting, await NextStatusAsync());
        Assert.Equal(RelayStatus.Offline, await NextStatusAsync());
    }

    [Theory]
    [InlineData(RelayProtocol.CloseEnded)]
    [InlineData(RelayProtocol.CloseReplaced)]
    public async Task Does_not_reconnect_when_the_relay_ends_the_match(int code)
    {
        await ConnectAsync();
        Assert.Equal(RelayStatus.Online, await NextStatusAsync());

        Assert.True(_sockets.TryDequeue(out var socket));
        await socket.CloseOutputAsync((WebSocketCloseStatus)code, "fin", CancellationToken.None);

        Assert.Equal(RelayStatus.Offline, await NextStatusAsync());
        await Task.Delay(300);
        Assert.Equal(1, _connections);
    }

    [Fact]
    public async Task Sending_without_connection_is_a_relay_error()
    {
        await Assert.ThrowsAsync<RelayException>(() => _relay.SendAsync(Ticket(), """{"type":"status"}"""));
    }

    [Fact]
    public async Task Disconnecting_stops_reconnecting()
    {
        await ConnectAsync();
        Assert.Equal(RelayStatus.Online, await NextStatusAsync());

        await _relay.DisconnectAsync();
        await Task.Delay(300);
        Assert.Equal(1, _connections);
        Assert.False(_statuses.Reader.TryRead(out _));
    }

    private Task ConnectAsync() => _relay.ConnectAsync(Ticket(), OnMessageAsync, OnStatusAsync);

    private Task OnMessageAsync(string message) => _messages.Writer.WriteAsync(message).AsTask();

    private Task OnStatusAsync(RelayStatus status) => _statuses.Writer.WriteAsync(status).AsTask();

    private Task<RelayStatus> NextStatusAsync() => _statuses.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

    private static async Task<string> NextAsync(Channel<string> channel, bool ignorePing = false)
    {
        while (true)
        {
            var message = await channel.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            if (!ignorePing || message != RelayProtocol.Ping)
            {
                return message;
            }
        }
    }

    private async Task ServerSendAsync(string message)
    {
        Assert.True(_sockets.TryPeek(out var socket));
        await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private async Task HandleAsync(HttpContext context)
    {
        if (_down || !context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        var offered = context.WebSockets.WebSocketRequestedProtocols;
        using var socket = await context.WebSockets.AcceptWebSocketAsync(RelayProtocol.SubProtocol);
        if (offered.Count != 2 || offered[0] != RelayProtocol.SubProtocol || offered[1] != GoodToken)
        {
            await socket.CloseOutputAsync((WebSocketCloseStatus)RelayProtocol.CloseRejected, "Partida desconocida", CancellationToken.None);
            return;
        }

        Interlocked.Increment(ref _connections);
        _sockets.Enqueue(socket);
        await socket.SendAsync(Encoding.UTF8.GetBytes(RelayProtocol.Ready), WebSocketMessageType.Text, true, CancellationToken.None);

        var buffer = new byte[16 * 1024];
        try
        {
            while (true)
            {
                var result = await socket.ReceiveAsync(buffer, CancellationToken.None);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                var text = Encoding.UTF8.GetString(buffer, 0, result.Count);
                await _received.Writer.WriteAsync(text);
                if (text == RelayProtocol.Ping)
                {
                    await socket.SendAsync(Encoding.UTF8.GetBytes(RelayProtocol.Pong), WebSocketMessageType.Text, true, CancellationToken.None);
                }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            // Conexión abortada en el test.
        }
    }
}
