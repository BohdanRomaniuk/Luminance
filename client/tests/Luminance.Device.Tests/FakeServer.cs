using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Web;

namespace Luminance.Device.Tests;

/// <summary>
/// A small web server in the place of the controller. Like that one it closes the connection
/// after every answer. It writes down what it is asked.
/// </summary>
internal sealed class FakeServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentQueue<Request> _requests = new();

    internal sealed record Request(string Method, string Path, IReadOnlyDictionary<string, string> Headers, byte[] Body)
    {
        public string? Header => Headers.GetValueOrDefault("X-Requested-With");
        public string? Origin => Headers.GetValueOrDefault("Origin");
        public string? ContentType => Headers.GetValueOrDefault("Content-Type");

        public Dictionary<string, string> Form
        {
            get
            {
                var values = HttpUtility.ParseQueryString(Encoding.UTF8.GetString(Body));
                return values.AllKeys.ToDictionary(k => k!, k => values[k]!);
            }
        }
    }

    /// <param name="Missing">Bytes at the end that are announced but never arrive.</param>
    internal sealed record Reply(int Code, string Type, byte[] Body, int Missing = 0)
    {
        public static Reply Json(string text) => new(200, "application/json", Encoding.UTF8.GetBytes(text));
        public static Reply Ok => Json("""{"ok":true}""");
        public static Reply Error(int code, string text) => new(code, "text/plain", Encoding.UTF8.GetBytes(text));
        public static Reply Sample(string name) => Json(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Answers", name + ".json")));
    }

    public FakeServer()
    {
        _listener.Start();
        Address = _listener.LocalEndpoint.ToString()!;
        _ = AcceptAsync();
    }

    public string Address { get; }

    /// <summary>The answer to a request; null closes the connection without one.</summary>
    public Func<Request, Reply?> Answer { get; set; } = _ => Reply.Ok;

    /// <summary>What to do with a WebSocket. When it returns, the connection is cut.</summary>
    public Func<WebSocket, Task>? Talk { get; set; }

    public IReadOnlyList<Request> Requests => [.. _requests];

    private async Task AcceptAsync()
    {
        try
        {
            while (true) _ = ServeAsync(await _listener.AcceptTcpClientAsync());
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // Closed: the test is over.
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        await Task.Yield();
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                if (await ReadAsync(stream) is not { } request) return;
                _requests.Enqueue(request);
                if (request.Headers.TryGetValue("Sec-WebSocket-Key", out string? key) && Talk is not null)
                {
                    string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"));
                    using var socket = WebSocket.CreateFromStream(stream, isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.Zero);
                    await Talk(socket);
                    return;
                }
                if (Answer(request) is not { } reply) return;
                await stream.WriteAsync(Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {reply.Code} X\r\nContent-Type: {reply.Type}\r\nContent-Length: {reply.Body.Length + reply.Missing}\r\nConnection: close\r\n\r\n"));
                await stream.WriteAsync(reply.Body);
            }
            catch (Exception e) when (e is IOException or SocketException or WebSocketException or ObjectDisposedException)
            {
                // The other side has gone away.
            }
        }
    }

    private static async Task<Request?> ReadAsync(NetworkStream stream)
    {
        var head = new List<byte>();
        var one = new byte[1];
        while (head.Count < 4 || head[^4] != '\r' || head[^2] != '\r' || head[^1] != '\n')
        {
            if (await stream.ReadAsync(one) == 0) return null;
            head.Add(one[0]);
        }
        string[] lines = Encoding.UTF8.GetString([.. head]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries), first = lines[0].Split(' ');
        Dictionary<string, string> headers = lines.Skip(1).Select(l => l.Split(": ", 2)).ToDictionary(l => l[0], l => l[1], StringComparer.OrdinalIgnoreCase);
        var body = new byte[int.Parse(headers.GetValueOrDefault("Content-Length", "0"))];
        await stream.ReadExactlyAsync(body);
        return new Request(first[0], first[1], headers, body);
    }

    public void Dispose() => _listener.Dispose();
}
