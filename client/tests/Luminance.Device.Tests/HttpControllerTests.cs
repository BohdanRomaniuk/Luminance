using System.Text;
using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Core.Mapping;
using static Luminance.Device.Tests.FakeServer;

namespace Luminance.Device.Tests;

public sealed class HttpControllerTests : IDisposable
{
    private readonly FakeServer _server = new();
    private readonly IController _controller;

    public HttpControllerTests() => _controller = new HttpController(_server.Address);

    public void Dispose()
    {
        _controller.Dispose();
        _server.Dispose();
    }

    [Fact]
    public async Task The_answers_of_the_firmware_are_understood()
    {
        _server.Answer = request => Reply.Sample(request.Path[(request.Path.LastIndexOf('/') + 1)..]);

        ControllerStatus status = await _controller.GetStatusAsync();
        Assert.Equal((1, "luminance-0000", true, "candycane", 50, 500), (status.Api, status.Host, status.On, status.Effect, status.Brightness, status.Leds));
        Assert.Equal((2989, 3000, true, 49), (status.Milliamps, status.LimitMa, status.Limited, status.Fps));
        Assert.Equal((MapView.Guessed, 0u, OwnNetwork.Open, JoinState.Idle), (status.LayoutDims, status.LayoutId, status.Wifi.Own, status.Wifi.State));

        ControllerSettings settings = await _controller.GetSettingsAsync();
        Assert.Equal((500, 1, 22), (settings["leds"], settings["order"], settings["pinLed"]));
        Assert.Equal([1, 600], settings.Range["leds"]);
        Assert.Equal("GRB", settings.Orders[settings["order"]]);
        Assert.Contains(22, settings.LedPins);

        NetworkList networks = await _controller.GetNetworksAsync();
        Assert.False(networks.Searching);
        Assert.Contains(new WifiNetwork("Café", -80, true), networks.Networks);
        Assert.Equal("abcdefgh23", (await _controller.GetWifiAsync()).OwnPassword);
    }

    [Fact]
    public async Task The_effects_of_the_firmware_are_those_of_the_preview()
    {
        _server.Answer = _ => Reply.Sample("effects");
        EffectCatalogue catalogue = await _controller.GetEffectsAsync();

        Assert.Equal(Effect.All.Select(e => (e.Key, e.Name, e.Group, e.Dims)), catalogue.Effects.Select(e => (e.Key, e.Name, e.Group, e.Dims)));
        foreach ((Effect ours, EffectState theirs) in Effect.All.Zip(catalogue.Effects))
        {
            Assert.Equal(ours.Params.Select(p => (p.Key, p.Name, p.Kind, p.Lowest, p.Highest, p.Initial)),
                theirs.Params.Select(p => (p.Key, p.Name, p.Kind, p.Min, p.Max, p.Initial)));
            Assert.Equal(ours.Params.Select(p => p.Extra), theirs.Params.Select(p => p.Options ?? p.Unit ?? ""));
        }
        Assert.Equal(Palette.All.Select(p => (p.Key, p.Name)), catalogue.Palettes.Select(p => (p.Key, p.Name)));
        Assert.All(catalogue.Palettes, p => Assert.Equal(8, p.Stops.Count));
        Assert.Equal(new LightColor(255, 0, 0), catalogue.Palettes[0].Stops[0]);
    }

    [Theory]
    [InlineData("\"wrong_password\"", JoinState.WrongPassword)]
    [InlineData("\"not_found\"", JoinState.NotFound)]
    [InlineData("\"no_address\"", JoinState.NoAddress)]
    [InlineData("\"connecting\"", JoinState.Connecting)]
    public async Task Outcomes_of_an_attempt_to_join_have_their_names(string text, JoinState expected)
    {
        _server.Answer = _ => Reply.Json($$"""{"state":"idle","attempt":{{text}},"name":"Home","own":"protected","ownName":"Luminance-12AB"}""");
        WifiState wifi = await _controller.GetWifiAsync();
        Assert.Equal((expected, OwnNetwork.Protected, null), (wifi.Attempt, wifi.Own, wifi.Ip));
    }

    [Fact]
    public async Task Changes_carry_the_header_of_the_application_and_no_origin()
    {
        _server.Answer = _ => Reply.Json("""{"ok":true,"rev":12}""");
        Assert.Equal(12, await _controller.ShowEffectAsync(new EffectChoice("gradient", new Dictionary<string, int> { ["speed"] = -50 })));
        await _controller.JoinWifiAsync("Мій дім & co", "p+s=1%");
        await _controller.ShowTestAsync(TestPicture.Led, 17, 30);
        await _controller.SetClockAsync(DateTimeOffset.FromUnixTimeSeconds(1_798_000_000));
        await _controller.ResetAsync(ResetTarget.Layout);

        Assert.All(_server.Requests, r => Assert.Equal(("POST", "luminance", null), (r.Method, r.Header, r.Origin)));
        Assert.Equal(["/api/effect", "/api/wifi", "/api/show", "/api/time", "/api/reset"], _server.Requests.Select(r => r.Path));
        Assert.Equal(new Dictionary<string, string> { ["effect"] = "gradient", ["speed"] = "-50" }, _server.Requests[0].Form);
        Assert.Equal(new Dictionary<string, string> { ["name"] = "Мій дім & co", ["password"] = "p+s=1%" }, _server.Requests[1].Form);
        Assert.Equal(new Dictionary<string, string> { ["what"] = "led", ["led"] = "17", ["seconds"] = "30" }, _server.Requests[2].Form);
        Assert.Equal("1798000000", _server.Requests[3].Form["utc"]);
        Assert.Equal("layout", _server.Requests[4].Form["what"]);
    }

    [Fact]
    public async Task A_map_travels_as_a_file_and_comes_back()
    {
        LedMap map = LedMap.Guess(50, 5).With([new LedPosition(3, 0.1f, 0.2f, 0.3f, LedFlags.ByHand)], id: 77);
        byte[]? stored = null;
        _server.Answer = request =>
        {
            if (request.Method == "GET") return stored is null ? Reply.Error(404, "No map.") : new Reply(200, "application/octet-stream", stored);
            int start = request.Body.AsSpan().IndexOf("LMAP"u8);
            stored = request.Body[start..(start + map.ToFile().Length)];
            return Reply.Ok;
        };

        Assert.Null(await _controller.GetMapAsync());
        await _controller.SendMapAsync(map);
        Assert.StartsWith("multipart/form-data", _server.Requests[1].ContentType);
        LedMap? back = await _controller.GetMapAsync();
        Assert.Equal(map.ToFile(), back?.ToFile());
    }

    [Fact]
    public async Task Own_pictures_travel_as_files_and_come_back()
    {
        var stored = new Dictionary<string, byte[]>();
        _server.Answer = request =>
        {
            switch (request.Method)
            {
                case "GET":
                    return stored.TryGetValue(request.Path, out byte[]? file) ? new Reply(200, "application/octet-stream", file) : Reply.Error(404, "There is no picture in this place.");
                case "DELETE":
                    stored.Remove(request.Path);
                    return Reply.Ok;
                default:
                    int start = request.Body.AsSpan().IndexOf("LFLM"u8);
                    stored[request.Path] = request.Body[start..(start + Film.Sample.ToFile().Length)];
                    return Reply.Ok;
            }
        };

        Assert.Null(await _controller.GetFilmAsync(3));
        await _controller.SendFilmAsync(3, Film.Sample);
        Assert.Equal(Film.Sample.Id, (await _controller.GetFilmAsync(3))?.Id);
        await _controller.ShowDrawingAsync(Film.Sample, 20);
        await _controller.DeleteFilmAsync(3);
        Assert.Null(await _controller.GetFilmAsync(3));

        Assert.Equal(["GET /api/film?slot=3", "POST /api/film?slot=3", "GET /api/film?slot=3", "POST /api/drawing?seconds=20", "DELETE /api/film?slot=3", "GET /api/film?slot=3"],
            _server.Requests.Select(r => $"{r.Method} {r.Path}"));
        Assert.All(_server.Requests.Where(r => r.Method != "GET"), r => Assert.Equal("luminance", r.Header));
    }

    [Fact]
    public async Task The_list_of_own_pictures_of_the_firmware_is_understood()
    {
        _server.Answer = _ => Reply.Sample("films");
        FilmList list = await _controller.GetFilmsAsync();
        Assert.Equal(Film.Slots, list.Slots);
        Assert.Equal([1, 4], list.Films.Select(f => f.Slot));
        Film sample = Film.Sample;
        Assert.Equal(new FilmEntry(4, sample.Id, sample.ToFile().Length, sample.Width, sample.Height, sample.Frames.Count), list.Films[1]);
    }

    [Fact]
    public async Task A_damaged_picture_is_no_picture()
    {
        byte[] file = Film.Sample.ToFile();
        file[100] ^= 1;
        _server.Answer = _ => new Reply(200, "application/octet-stream", file);
        var e = await Assert.ThrowsAsync<ControllerException>(() => _controller.GetFilmAsync(0));
        Assert.Equal(ControllerProblem.NotUnderstood, e.Problem);
    }

    [Fact]
    public async Task A_refusal_gives_the_reason_of_the_controller()
    {
        _server.Answer = _ => Reply.Error(400, "There is no effect \"x\".");
        var e = await Assert.ThrowsAsync<ControllerException>(() => _controller.ShowEffectAsync(new EffectChoice("x")));
        Assert.Equal((ControllerProblem.Refused, "There is no effect \"x\"."), (e.Problem, e.Message));
        Assert.Single(_server.Requests);
    }

    [Theory]
    [InlineData(200, "text/html", "<html>The page of a router</html>")]
    [InlineData(404, "text/html", "<html>Not here</html>")]
    [InlineData(200, "application/json", "{\"api\":")]
    public async Task Another_device_at_the_address_is_recognised(int code, string type, string text)
    {
        _server.Answer = _ => new Reply(code, type, Encoding.UTF8.GetBytes(text));
        var e = await Assert.ThrowsAsync<ControllerException>(() => _controller.GetStatusAsync());
        Assert.Equal(ControllerProblem.NotUnderstood, e.Problem);
    }

    [Fact]
    public async Task A_lost_request_is_sent_once_more()
    {
        int asked = 0;
        _server.Answer = _ => ++asked == 1 ? null : Reply.Sample("status");
        Assert.Equal("Luminance", (await _controller.GetStatusAsync()).Name);
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task An_answer_that_breaks_off_is_asked_for_once_more()
    {
        int asked = 0;
        _server.Answer = _ => ++asked == 1 ? new Reply(200, "application/json", "{\"api\":1,"u8.ToArray(), Missing: 400) : Reply.Sample("status");
        Assert.Equal("Luminance", (await _controller.GetStatusAsync()).Name);
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task Nobody_at_the_address_is_reported()
    {
        _server.Dispose();
        var e = await Assert.ThrowsAsync<ControllerException>(() => _controller.GetStatusAsync());
        Assert.Equal(ControllerProblem.NoAnswer, e.Problem);
    }

    [Fact]
    public async Task Requests_of_a_closed_connection_end_without_an_answer()
    {
        var waiting = new TaskCompletionSource();
        _server.Answer = _ => { waiting.Task.Wait(3000); return null; };
        Task<ControllerStatus> onItsWay = _controller.GetStatusAsync(), next = _controller.GetStatusAsync();
        await Task.Delay(100);
        _controller.Dispose();
        foreach (Task<ControllerStatus> request in new[] { onItsWay, next, _controller.GetStatusAsync() })
        {
            var e = await Assert.ThrowsAsync<ControllerException>(() => request.WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.Equal(ControllerProblem.NoAnswer, e.Problem);
        }
        waiting.SetResult();
    }

    [Fact]
    public async Task Giving_up_is_no_error_of_the_controller()
    {
        var waiting = new TaskCompletionSource();
        _server.Answer = _ => { waiting.Task.Wait(3000); return null; };
        using var cancel = new CancellationTokenSource(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _controller.GetStatusAsync(cancel.Token));
        waiting.SetResult();
    }

    [Theory]
    [InlineData("192.168.1.50", "192.168.1.50")]
    [InlineData(" http://192.168.1.50/ ", "192.168.1.50")]
    [InlineData("luminance-12ab.local", "luminance-12ab.local")]
    [InlineData("10.0.2.2:8080", "10.0.2.2:8080")]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("my tree", null)]
    [InlineData("192.168.1.50/json", null)]
    [InlineData("user@host", null)]
    [InlineData("host:port", null)]
    public void Addresses_are_taken_as_they_are_typed(string? typed, string? expected) => Assert.Equal(expected, HttpController.AddressFrom(typed));
}
