using System.Buffers.Binary;
using System.Net.WebSockets;

namespace Luminance.Device;

/// <summary>Scan mode over the WebSocket of the controller; the messages are listed in docs/protocol.md.</summary>
internal sealed class SocketScanLink : IScanLink
{
    private const byte Load = 0x01, Show = 0x02, Colors = 0x03, End = 0x04, Shown = 0x82;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1.5);
    private const int Attempts = 4;

    private readonly ClientWebSocket _socket;
    private readonly CancellationTokenSource _end = new();
    private readonly Task _listener;
    private readonly Lock _lock = new();
    private TaskCompletionSource<(byte Status, uint Time)>? _waiting;    // for the answer to the picture _number
    private ushort _number;
    private uint _lastTime;
    private long _time;    // microseconds, without the jump back to 0 after 71 minutes

    private SocketScanLink(ClientWebSocket socket, ScanOffer offer)
    {
        _socket = socket;
        (Leds, Pictures, Level) = (offer.Leds, offer.Pictures, offer.Level);
        _listener = ListenAsync();
    }

    public int Leds { get; }
    public int Pictures { get; }
    public int Level { get; }

    public static async Task<IScanLink> OpenAsync(string address, ScanOffer offer, CancellationToken cancel)
    {
        for (int attempt = 1; ; ++attempt)
        {
            var socket = new ClientWebSocket();
            socket.Options.Proxy = null;
            socket.Options.KeepAliveInterval = TimeSpan.Zero;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(TimeSpan.FromSeconds(6));
            try
            {
                await socket.ConnectAsync(new Uri($"ws://{address}/ws"), limit.Token).ConfigureAwait(false);
                return new SocketScanLink(socket, offer);
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException && !cancel.IsCancellationRequested)
            {
                socket.Dispose();
                if (attempt == 2) throw new ControllerException(ControllerProblem.NoAnswer, $"No scan connection to {address}.", e);
            }
        }
    }

    public Task SetLevelsAsync(int red, int green, int blue, CancellationToken cancel) =>
        SendAsync([Colors, 0, 0, 0, Limited(red), 0, 0, 0, Limited(green), 0, 0, 0, Limited(blue)], cancel);

    private byte Limited(int level) => (byte)Math.Clamp(level, 0, Level);

    public Task LoadAsync(int picture, byte[] bits, CancellationToken cancel) => SendAsync([Load, (byte)picture, .. bits], cancel);

    public async Task<TimeSpan> ShowAsync(int picture, CancellationToken cancel)
    {
        for (int attempt = 1; attempt <= Attempts; ++attempt)
        {
            var answer = new TaskCompletionSource<(byte Status, uint Time)>(TaskCreationOptions.RunContinuationsAsynchronously);
            ushort number;
            lock (_lock)
            {
                number = _number = (ushort)(_number == ushort.MaxValue ? 1 : _number + 1);
                _waiting = answer;
            }
            await SendAsync([Show, (byte)picture, (byte)number, (byte)(number >> 8)], cancel).ConfigureAwait(false);
            // The answer, or the end of the connection, or silence.
            Task first = await Task.WhenAny(answer.Task, _listener, Task.Delay(Patience, cancel)).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            if (first == _listener) break;
            if (first != answer.Task) continue;
            (byte status, uint time) = await answer.Task.ConfigureAwait(false);
            if (status == 0) return Continued(time);
            throw new ControllerException(ControllerProblem.NotUnderstood, $"Picture {picture} was not loaded.");
        }
        throw new ControllerException(ControllerProblem.NoAnswer, "The connection was lost during the scan.");
    }

    private TimeSpan Continued(uint time)
    {
        _time += unchecked(time - _lastTime);
        _lastTime = time;
        return TimeSpan.FromMicroseconds(_time);
    }

    private async Task SendAsync(byte[] message, CancellationToken cancel)
    {
        try
        {
            await _socket.SendAsync(message, WebSocketMessageType.Binary, true, cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (e is WebSocketException or InvalidOperationException or IOException)
        {
            throw new ControllerException(ControllerProblem.NoAnswer, "The connection was lost during the scan.", e);
        }
    }

    // Ends when the connection does. The texts are meant for the WLED application and are ignored.
    private async Task ListenAsync()
    {
        var buffer = new byte[4096];
        try
        {
            int have = 0;
            while (true)
            {
                ValueWebSocketReceiveResult part = await _socket.ReceiveAsync(buffer.AsMemory(have), _end.Token).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) return;
                have += part.Count;
                if (!part.EndOfMessage && have < buffer.Length) continue;
                if (part.MessageType == WebSocketMessageType.Binary && have >= 8 && buffer[0] == Shown)
                {
                    lock (_lock)
                    {
                        if (BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(2)) == _number)
                            _waiting?.TrySetResult((buffer[1], BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(4))));
                    }
                }
                have = 0;
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await _socket.SendAsync(new byte[] { End }, WebSocketMessageType.Binary, true, limit.Token).ConfigureAwait(false);
            await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, limit.Token).ConfigureAwait(false);
            await _listener.WaitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or InvalidOperationException or IOException)
        {
            // Gone already. The controller ends the scan by itself after a minute.
        }
        await _end.CancelAsync().ConfigureAwait(false);
        await _listener.ConfigureAwait(false);
        _socket.Dispose();
        _end.Dispose();
    }
}
