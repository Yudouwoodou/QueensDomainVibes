using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace QueensDomainVibes.Transport;

public interface ICowTipperTransport
{
    bool IsConnected { get; }
    void EnqueueEffect(int strength, double seconds, string pattern, int intensity);
    void EnqueueLevels(int allLevel, int intensity, string action, int ttlMs = CowTipperProtocol.DefaultTtlMs);
    void EnqueueStop();
}

/// <summary>
/// Keeps a connection to CowTipper's Mod API on a background task. Messages are queued without waiting, and
/// dropped while there is no connection, so that nothing old plays after a reconnect.
/// </summary>
public sealed class CowTipperClient : ICowTipperTransport, IDisposable
{
    private const int MaxQueuedFrames = 128;
    private const int ReceiveBufferBytes = 16 * 1024;
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CloseReplyTimeout = TimeSpan.FromMilliseconds(500);

    private readonly Func<int> _getPort;
    private readonly string _modVersion;
    private readonly TimeSpan _reconnectDelay;
    private readonly Action<string>? _log;

    private readonly CancellationTokenSource _cts = new();
    private readonly Channel<string> _outbound = Channel.CreateBounded<string>(
        new BoundedChannelOptions(MaxQueuedFrames)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

    private Task? _backgroundTask;
    private volatile bool _isConnected;
    private volatile bool _disposed;

    /// <param name="getPort">Read before each connection attempt, so that a changed setting is picked up.</param>
    public CowTipperClient(
        Func<int> getPort,
        string modVersion,
        Action<string>? log = null,
        TimeSpan? reconnectDelay = null)
    {
        _getPort = getPort;
        _modVersion = modVersion;
        _log = log;
        _reconnectDelay = reconnectDelay ?? TimeSpan.FromSeconds(3);
    }

    public bool IsConnected => _isConnected;

    public void Start() => _backgroundTask ??= Task.Run(() => ConnectionLoopAsync(_cts.Token));

    public void EnqueueEffect(int strength, double seconds, string pattern, int intensity) =>
        Enqueue(CowTipperProtocol.BuildEffect(strength, seconds, pattern, intensity));

    public void EnqueueLevels(int allLevel, int intensity, string action, int ttlMs = CowTipperProtocol.DefaultTtlMs) =>
        Enqueue(CowTipperProtocol.BuildLevels(allLevel, intensity, action, ttlMs));

    public void EnqueueStop() => Enqueue(CowTipperProtocol.BuildStop());

    /// <summary>Sends a last <c>stop</c> if connected, then closes the connection.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        bool wasConnected = _isConnected;
        EnqueueStop();
        _disposed = true;
        _outbound.Writer.TryComplete();

        // Completing the queue makes the send loop finish what is queued, and then the session ends.
        if (wasConnected)
        {
            _backgroundTask?.Wait(ShutdownTimeout);
        }

        _cts.Cancel();
        _backgroundTask?.Wait(ShutdownTimeout);
        _cts.Dispose();
    }

    private void Enqueue(string json)
    {
        if (_isConnected)
        {
            _outbound.Writer.TryWrite(json);
        }
    }

    private async Task ConnectionLoopAsync(CancellationToken ct)
    {
        bool reportedOffline = false;
        while (!_disposed)
        {
            var uri = new Uri($"ws://127.0.0.1:{_getPort()}/mod");
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.Proxy = null;
                await socket.ConnectAsync(uri, ct).ConfigureAwait(false);
                reportedOffline = false;
                _log?.Invoke($"Connected to {uri}");
                await RunSessionAsync(socket, ct).ConfigureAwait(false);
                _log?.Invoke("Connection to CowTipper closed");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                if (!reportedOffline)
                {
                    reportedOffline = true;
                    _log?.Invoke($"No connection to CowTipper at {uri} ({ex.Message}). " +
                                 $"Trying again every {_reconnectDelay.TotalSeconds:0.#} s");
                }
            }

            if (!_disposed)
            {
                await Task.Delay(_reconnectDelay, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task RunSessionAsync(ClientWebSocket socket, CancellationToken ct)
    {
        while (_outbound.Reader.TryRead(out _))
        {
            // Left over from the previous connection.
        }

        await SendAsync(socket, CowTipperProtocol.BuildHello(_modVersion), ct).ConfigureAwait(false);
        _isConnected = true;

        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task receiving = ReceiveLoopAsync(socket, sessionCts.Token);
        Task sending = SendLoopAsync(socket, sessionCts.Token);
        try
        {
            Task first = await Task.WhenAny(receiving, sending).ConfigureAwait(false);
            await first.ConfigureAwait(false);
            if (first == sending)
            {
                // Shutting down. Let CowTipper answer the close, so that it has read the last stop.
                await receiving.WaitAsync(CloseReplyTimeout, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _isConnected = false;
            await sessionCts.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(receiving, sending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task SendLoopAsync(ClientWebSocket socket, CancellationToken ct)
    {
        await foreach (string json in _outbound.Reader.ReadAllAsync(ct).ConfigureAwait(false))
        {
            await SendAsync(socket, json, ct).ConfigureAwait(false);
        }

        // The queue only completes on shutdown.
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Closing", ct).ConfigureAwait(false);
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken ct)
    {
        byte[] buffer = new byte[ReceiveBufferBytes];
        using var message = new MemoryStream();
        while (true)
        {
            WebSocketReceiveResult result = await socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                HandleServerMessage(Encoding.UTF8.GetString(message.ToArray()));
                message.SetLength(0);
            }
        }
    }

    private void HandleServerMessage(string json)
    {
        CowTipperServerFrame? frame = CowTipperProtocol.ParseServerFrame(json);
        switch (frame?.Type)
        {
            case "welcome":
                _log?.Invoke($"CowTipper welcome: API version {frame.ApiVersion}, {frame.ToyCount ?? 0} toy(s)");
                break;

            case "toys":
                _log?.Invoke($"CowTipper toys changed: {frame.ToyCount ?? 0} toy(s)");
                break;

            case "error":
                _log?.Invoke($"CowTipper rejected a message: {frame.ErrorMessage}");
                break;
        }
    }

    private static Task SendAsync(ClientWebSocket socket, string json, CancellationToken ct) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, endOfMessage: true, ct);
}
