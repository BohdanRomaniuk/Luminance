using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using static Luminance.Device.Tests.FakeServer;

namespace Luminance.Device.Tests;

public sealed class SocketScanLinkTests : IDisposable
{
    private readonly FakeServer _server = new();
    private readonly IController _controller;
    private readonly ConcurrentQueue<byte[]> _messages = new();
    private Func<byte[], byte[]?> _answer = Shown;

    public SocketScanLinkTests()
    {
        _controller = new HttpController(_server.Address);
        _server.Answer = _ => Reply.Json("""{"leds":10,"pictures":20,"level":40,"silence":60}""");
        _server.Talk = async socket =>
        {
            // The firmware greets everybody like a WLED controller.
            await socket.SendAsync(Encoding.UTF8.GetBytes(new string(' ', 9000) + "{}"), WebSocketMessageType.Text, true, default);
            var buffer = new byte[1000];
            while (true)
            {
                WebSocketReceiveResult got = await socket.ReceiveAsync(buffer, default);
                if (got.MessageType == WebSocketMessageType.Close) break;
                _messages.Enqueue(buffer[..got.Count]);
                if (_answer(buffer[..got.Count]) is { } answer) await socket.SendAsync(answer, WebSocketMessageType.Binary, true, default);
            }
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, default);
        };
    }

    public void Dispose()
    {
        _controller.Dispose();
        _server.Dispose();
    }

    private static byte[]? Shown(byte[] message) => message[0] == 2 ? [0x82, 0, message[2], message[3], 1, 0, 0, 0] : null;

    [Fact]
    public async Task The_messages_are_those_of_the_protocol()
    {
        await using (IScanLink link = await _controller.StartScanAsync())
        {
            Assert.Equal((10, 20, 40), (link.Leds, link.Pictures, link.Level));
            await link.LoadAsync(5, [0x1B, 0xE4, 0x03]);
            await link.SetLevelsAsync(20, 100, -1);
            await link.ShowAsync(5);
            await link.ShowAsync(5);
        }
        Assert.Equal([
            [1, 5, 0x1B, 0xE4, 0x03],
            [3, 0, 0, 0, 20, 0, 0, 0, 40, 0, 0, 0, 0],
            [2, 5, 1, 0],
            [2, 5, 2, 0],
            [4],
        ], _messages);
        Assert.Equal("1", _server.Requests[0].Form["on"]);
        Assert.Null(_server.Requests[1].Origin);
    }

    [Fact]
    public async Task The_clock_of_the_controller_may_begin_anew()
    {
        // After 71 minutes the microseconds no longer fit into four bytes.
        uint[] times = [0xFFFF_0000, 0xFFFF_FF00, 0x0000_0F00];
        int asked = 0;
        _answer = message => message[0] == 2 ? [0x82, 0, message[2], message[3], .. BitConverter.GetBytes(times[asked++])] : null;
        await using IScanLink link = await _controller.StartScanAsync();
        TimeSpan first = await link.ShowAsync(0), second = await link.ShowAsync(0), third = await link.ShowAsync(0);
        Assert.Equal((0xFF00, 0x1000), ((second - first).TotalMicroseconds, (third - second).TotalMicroseconds));
    }

    [Fact]
    public async Task A_picture_that_is_not_confirmed_is_asked_for_again()
    {
        int asked = 0;
        _answer = message => message[0] == 2 && ++asked < 3 ? null : Shown(message);
        await using IScanLink link = await _controller.StartScanAsync();
        await link.ShowAsync(0);
        Assert.Equal(3, asked);
    }

    [Fact]
    public async Task An_old_answer_does_not_confirm_a_new_picture()
    {
        _answer = message => message[0] == 2 ? [0x82, 0, 0x55, 0x55, 0, 0, 0, 0] : null;
        await using IScanLink link = await _controller.StartScanAsync();
        using var cancel = new CancellationTokenSource(500);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => link.ShowAsync(0, cancel.Token));
    }

    [Fact]
    public async Task A_picture_that_was_never_loaded_is_an_error()
    {
        _answer = message => message[0] == 2 ? [0x82, 1, message[2], message[3], 0, 0, 0, 0] : null;
        await using IScanLink link = await _controller.StartScanAsync();
        var e = await Assert.ThrowsAsync<ControllerException>(() => link.ShowAsync(9));
        Assert.Equal(ControllerProblem.NotUnderstood, e.Problem);
    }

    [Fact]
    public async Task The_end_of_the_connection_is_noticed_at_once()
    {
        _server.Talk = socket => socket.ReceiveAsync(new byte[100], default);
        await using IScanLink link = await _controller.StartScanAsync();
        var e = await Assert.ThrowsAsync<ControllerException>(() => link.ShowAsync(0).WaitAsync(TimeSpan.FromSeconds(1)));
        Assert.Equal(ControllerProblem.NoAnswer, e.Problem);
    }
}
