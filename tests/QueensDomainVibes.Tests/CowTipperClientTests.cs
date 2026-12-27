using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using QueensDomainVibes.Transport;
using Xunit;

namespace QueensDomainVibes.Tests;

/// <summary>Runs the client against a small WebSocket server on a free loopback port.</summary>
public sealed class CowTipperClientTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task SendsHelloFirst_WithoutOrigin_AndStopWhenClosed()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var log = new ConcurrentQueue<string>();
        var client = NewClient(listener, log);
        client.EnqueueEffect(99, 1, "steady", 99); // Not connected, so dropped.
        client.Start();

        using Connection connection = await AcceptAsync(listener);
        Assert.DoesNotContain("\r\nOrigin:", connection.Request, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("GET /mod ", connection.Request);
        Assert.Equal(CowTipperProtocol.BuildHello("0.1.0"), await connection.ReceiveAsync());
        await connection.SendAsync("""{"type":"welcome","apiVersion":1,"toys":[]}""");
        await WaitUntilAsync(() => client.IsConnected && log.Any(line => line.Contains("welcome")));

        client.EnqueueLevels(25, 25, "test");
        client.EnqueueEffect(75, 1, "steady", 75);
        Task disposing = Task.Run(client.Dispose);

        Assert.Equal(CowTipperProtocol.BuildLevels(25, 25, "test"), await connection.ReceiveAsync());
        Assert.Equal(CowTipperProtocol.BuildEffect(75, 1, "steady", 75), await connection.ReceiveAsync());
        Assert.Equal(CowTipperProtocol.BuildStop(), await connection.ReceiveAsync());
        Assert.Null(await connection.ReceiveAsync()); // Closed.
        await disposing.WaitAsync(Timeout);
    }

    [Fact]
    public async Task ReconnectsAfterTheConnectionIsLost_WithoutPlayingOldMessages()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = NewClient(listener, []);
        client.Start();

        using (Connection first = await AcceptAsync(listener))
        {
            await first.ReceiveAsync();
            await WaitUntilAsync(() => client.IsConnected);
        }

        await WaitUntilAsync(() => !client.IsConnected);
        client.EnqueueEffect(99, 1, "steady", 99);

        using Connection second = await AcceptAsync(listener);
        Assert.Equal(CowTipperProtocol.BuildHello("0.1.0"), await second.ReceiveAsync());
        await WaitUntilAsync(() => client.IsConnected);
        client.EnqueueEffect(10, 1, "steady", 10);
        Assert.Equal(CowTipperProtocol.BuildEffect(10, 1, "steady", 10), await second.ReceiveAsync());
    }

    private static CowTipperClient NewClient(TcpListener listener, ConcurrentQueue<string> log)
    {
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        return new CowTipperClient(() => port, "0.1.0", log.Enqueue, TimeSpan.FromMilliseconds(200));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }

    private static async Task<Connection> AcceptAsync(TcpListener listener)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        TcpClient tcp = await listener.AcceptTcpClientAsync(timeout.Token);
        NetworkStream stream = tcp.GetStream();

        var request = new StringBuilder();
        byte[] one = new byte[1];
        while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            await stream.ReadExactlyAsync(one, timeout.Token);
            request.Append((char)one[0]);
        }

        const string keyHeader = "Sec-WebSocket-Key:";
        string key = request.ToString().Split("\r\n")
            .Single(line => line.StartsWith(keyHeader, StringComparison.OrdinalIgnoreCase))[keyHeader.Length..].Trim();
        string accept = Convert.ToBase64String(
            SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
            $"Sec-WebSocket-Accept: {accept}\r\n\r\n"), timeout.Token);

        var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true });
        return new Connection(tcp, socket, request.ToString());
    }

    private sealed record Connection(TcpClient Tcp, WebSocket Socket, string Request) : IDisposable
    {
        /// <summary>The next message, or null when the client closed the connection.</summary>
        public async Task<string?> ReceiveAsync()
        {
            using var timeout = new CancellationTokenSource(Timeout);
            byte[] buffer = new byte[4096];
            WebSocketReceiveResult result = await Socket.ReceiveAsync(buffer, timeout.Token);
            if (result.MessageType != WebSocketMessageType.Close)
            {
                return Encoding.UTF8.GetString(buffer, 0, result.Count);
            }

            await Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
            return null;
        }

        public Task SendAsync(string json) =>
            Socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);

        public void Dispose()
        {
            Socket.Dispose();
            Tcp.Dispose();
        }
    }
}
