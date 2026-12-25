using System.Diagnostics;
using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;

namespace Luminance.Device.Demo;

/// <summary>
/// A controller with a tree that exist only in the computer. It lets the application be tried
/// out without hardware, and tests it.
/// </summary>
public sealed class DemoController : IController
{
    private const int MostMilliamps = 20000;
    private static readonly string[] ColorOrders = ["RGB", "GRB", "BRG", "RBG", "GBR", "BGR"];
    private static readonly int[] Pins = [4, 5, 13, 14, 15, 16, 17, 18, 19, 21, 22, 23, 25, 26, 27, 32, 33];

    // Key, lowest, highest, value at the beginning. As in tree/settings.h, but for a smaller tree with a strong supply.
    private static readonly (string Key, int Lowest, int Highest, int Initial)[] Table =
    [
        ("on", 0, 1, 1), ("effect", 0, Effect.All.Count - 1, 3), ("brightness", 1, 100, 50), ("blendMs", 0, 5000, 1200),
        ("rotate", 0, 1, 0), ("rotateS", 5, 3600, 60), ("favourites", 0, (1 << Effect.All.Count) - 1, (1 << 20) - 1),
        ("timer", 0, 1, 0), ("timerOn", 0, 1439, 960), ("timerOff", 0, 1439, 1380), ("supplyMa", 500, MostMilliamps, 10000),
        ("leds", 1, LedMap.MaxLeds, 300), ("order", 0, 5, 1), ("pinLed", 0, 39, 22), ("windings", 1, 40, 10), ("alone", 0, 1, 0),
    ];

    private readonly Lock _lock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly int _seed;
    private readonly Dictionary<string, int> _settings = Table.ToDictionary(s => s.Key, s => s.Initial);
    private readonly EffectPlayer[] _players = [.. Effect.All.Select(e => new EffectPlayer(e) { Text = "Merry Christmas!" })];
    private readonly List<(TimeSpan Since, byte[] Colors)> _scan = [];
    private string _name = "Demo", _timeZone = "EET-2EEST,M3.5.0/3,M10.5.0/4", _text = "Merry Christmas!";
    private int _rev = 1;
    private LedMap? _map;
    private DemoScanLink? _link;
    private (TestPicture Picture, int Led, TimeSpan Since, TimeSpan Until) _test;
    private readonly Film?[] _films = new Film?[Film.Slots];
    private readonly EffectPlayer _drawing = new(Effect.ByKey("film")!);
    private TimeSpan _drawingUntil;
    private (string Name, JoinState Attempt, TimeSpan Until) _wifi = ("Home", JoinState.Connected, TimeSpan.Zero);

    /// <param name="seed">Another number gives another tree.</param>
    public DemoController(int leds = 300, int seed = 7)
    {
        _seed = seed;
        _settings["leds"] = leds;
        Tree = VirtualTree.Create(leds, seed);
        UseFilms();
    }

    public string Address => "demo";

    /// <summary>Where the LEDs really are.</summary>
    public VirtualTree Tree { get; private set; }

    /// <summary>The clock all moments below are measured with.</summary>
    public TimeSpan Now => _clock.Elapsed;

    /// <summary>What the LEDs show at a moment that has just passed: red, green and blue for each.</summary>
    public byte[] ColorsAt(TimeSpan moment)
    {
        lock (_lock)
        {
            if (_scan.Count > 0) return _scan.FindLast(s => s.Since <= moment).Colors ?? _scan[0].Colors;
            return DrawAt(moment, out _);
        }
    }

    private byte[] DrawAt(TimeSpan now, out bool limited)
    {
        LedMap map = CurrentMap();
        var light = new LightColor[map.Count];
        TestPicture test = now < _test.Until ? _test.Picture : TestPicture.None;
        float brightness = _settings["brightness"] / 100f;
        EffectPlayer player = _players[_settings["effect"]];
        if (now < _drawingUntil) _drawing.Draw(map, now, light);
        else if (test == TestPicture.None && _settings["on"] != 0) player.Draw(map, now, light);
        for (int led = 0; led < light.Length; ++led)
        {
            light[led] = test switch
            {
                TestPicture.Band => TestBand.At((float)(now - _test.Since).TotalSeconds, map, map[led]),
                TestPicture.Led => led == _test.Led ? new LightColor(255, 255, 255) : new LightColor(0, 0, 10),
                TestPicture.Identify => (int)(now - _test.Since).TotalSeconds % 2 == 0 ? new LightColor(255, 255, 255) : LightColor.Black,
                TestPicture.Order => led == light.Length - 1 ? new LightColor(255, 255, 255)
                    : led switch { 0 => new LightColor(255, 0, 0), 1 => new LightColor(0, 255, 0), 2 => new LightColor(0, 0, 255), _ => LightColor.Black },
                _ => light[led] * brightness,
            };
        }

        float spare = _settings["supplyMa"] - 150f - light.Length, needed = light.Sum(c => c.R + c.G + c.B) * 55f / 765f;
        float share = needed > spare ? Math.Max(spare, 0f) / needed : 1f;
        limited = share < 1f;
        return [.. light.SelectMany(c => new[] { (byte)(c.R * share), (byte)(c.G * share), (byte)(c.B * share) })];
    }

    private LedMap CurrentMap() => _map ?? LedMap.Guess(_settings["leds"], _settings["windings"]);

    public Task<ControllerStatus> GetStatusAsync(CancellationToken cancel = default) => Locked(() =>
    {
        byte[] colors = DrawAt(Now, out bool limited);
        return new ControllerStatus
        {
            Api = 1, Id = "demo", Name = _name, Host = "demo", Version = "demo", Rev = _rev, Uptime = (long)Now.TotalSeconds,
            ClockSet = true, On = _settings["on"] != 0, Effect = Effect.All[_settings["effect"]].Key, Brightness = _settings["brightness"],
            Showing = _link is not null ? "scan" : Now < _drawingUntil ? "drawing" : Now < _test.Until ? _test.Picture.ToString().ToLowerInvariant() : "none",
            Leds = _settings["leds"], LayoutId = _map?.Id ?? 0, LayoutDims = _map?.View ?? MapView.Guessed,
            Milliamps = 150 + colors.Length / 3 + (int)(colors.Sum(c => c) * 55f / 765f), LimitMa = _settings["supplyMa"], Limited = limited,
            Fps = 50, Wifi = Wifi() with { OwnPassword = null },
        };
    });

    public Task<ControllerSettings> GetSettingsAsync(CancellationToken cancel = default) => Locked(Settings);

    private ControllerSettings Settings() => new()
    {
        Rev = _rev, Values = new Dictionary<string, int>(_settings), Range = Table.ToDictionary(s => s.Key, s => new[] { s.Lowest, s.Highest }),
        Orders = ColorOrders, LedPins = Pins, Name = _name, TimeZone = _timeZone,
    };

    public Task<ControllerSettings> ChangeSettingsAsync(IReadOnlyDictionary<string, string> changes, CancellationToken cancel = default) => Locked(() =>
    {
        // All or nothing, like the real one.
        foreach ((string key, string value) in changes)
        {
            if (key is "name" or "timeZone") continue;
            if (!_settings.ContainsKey(key)) throw new ControllerException(ControllerProblem.Refused, $"There is no setting \"{key}\".");
            if (!int.TryParse(value, out _)) throw new ControllerException(ControllerProblem.Refused, $"\"{key}\" must be a whole number.");
        }
        foreach ((string key, string value) in changes)
        {
            if (key == "name") _name = value;
            else if (key == "timeZone") _timeZone = value;
            else
            {
                (_, int lowest, int highest, _) = Table.First(s => s.Key == key);
                _settings[key] = Math.Clamp(int.Parse(value), lowest, highest);
            }
        }
        if (_settings["leds"] != Tree.Leds.Count)
        {
            Tree = VirtualTree.Create(_settings["leds"], _seed);
            _map = null;
        }
        ++_rev;
        return Settings();
    });

    public Task<EffectCatalogue> GetEffectsAsync(CancellationToken cancel = default) => Locked(() => new EffectCatalogue
    {
        Rev = _rev,
        Text = _text,
        Palettes = [.. Palette.All.Select(p => new PaletteState
        {
            Key = p.Key, Name = p.Name,
            Colors = string.Concat(Enumerable.Range(0, 8).Select(i => p.At(i / 7f)).Select(c => $"{(int)c.R:x2}{(int)c.G:x2}{(int)c.B:x2}")),
        })],
        Effects = [.. _players.Select(player => new EffectState
        {
            Key = player.Effect.Key, Name = player.Effect.Name, Group = player.Effect.Group, Dims = player.Effect.Dims,
            Params = [.. player.Effect.Params.Select((p, i) => new ParamState
            {
                Key = p.Key, Name = p.Name, Kind = p.Kind, Min = p.Lowest, Max = p.Highest, Initial = p.Initial,
                Options = p.Kind == ParamKind.Choice ? p.Extra : null, Unit = p.Kind == ParamKind.Range ? p.Extra : null, Value = player.Values[i],
            })],
        })],
    });

    public Task<int> ShowEffectAsync(EffectChoice choice, CancellationToken cancel = default) => Locked(() =>
    {
        int number = choice.Key is null ? _settings["effect"] : _players.ToList().FindIndex(p => p.Effect.Key == choice.Key);
        if (number < 0) throw new ControllerException(ControllerProblem.Refused, $"There is no effect \"{choice.Key}\".");
        EffectPlayer player = _players[number];
        if (choice.Reset) player.Effect.InitialValues().CopyTo(player.Values, 0);
        foreach ((string key, int value) in choice.Values ?? new Dictionary<string, int>()) player.Set(key, value);
        if (choice.Text is not null)
        {
            _text = choice.Text;
            foreach (EffectPlayer p in _players) p.Text = _text;
        }
        (_settings["effect"], _settings["on"], _test, _drawingUntil) = (number, 1, default, default);
        UseFilms();
        return ++_rev;
    });

    public Task ShowTestAsync(TestPicture picture, int led = 0, int seconds = 10, CancellationToken cancel = default) => Locked(() =>
    {
        _drawingUntil = default;
        return _test = (picture, led, Now, Now + TimeSpan.FromSeconds(seconds));
    });

    public Task<FilmList> GetFilmsAsync(CancellationToken cancel = default) => Locked(() => new FilmList
    {
        Rev = _rev, Slots = _films.Length,
        Films = [.. _films.Index().Where(f => f.Item is not null).Select(f => new FilmEntry(f.Index, f.Item!.Id, f.Item.ToFile().Length, f.Item.Width, f.Item.Height, f.Item.Frames.Count))],
    });

    public Task<Film?> GetFilmAsync(int slot, CancellationToken cancel = default) => Locked(() => slot >= 0 && slot < _films.Length ? _films[slot] : null);

    public Task SendFilmAsync(int slot, Film film, CancellationToken cancel = default) => Locked(() => Keep(slot, Film.FromFile(film.ToFile())));

    public Task DeleteFilmAsync(int slot, CancellationToken cancel = default) => Locked(() => Keep(slot, null));

    private int Keep(int slot, Film? film)
    {
        if (slot < 0 || slot >= _films.Length) throw new ControllerException(ControllerProblem.Refused, "There is no such place for a picture.");
        _films[slot] = film;
        UseFilms();
        return ++_rev;
    }

    // Each player of the effect "film" shows the picture its parameter stands for, or the example.
    private void UseFilms()
    {
        EffectPlayer player = _players.First(p => p.Effect == _drawing.Effect);
        player.Film = _films[player["film"]] ?? Film.Sample;
    }

    public Task ShowDrawingAsync(Film film, int seconds = 60, CancellationToken cancel = default) => Locked(() =>
    {
        _players.First(p => p.Effect == _drawing.Effect).Values.CopyTo(_drawing.Values, 0);
        _drawing.Film = Film.FromFile(film.ToFile());
        return _drawingUntil = Now + TimeSpan.FromSeconds(seconds);
    });

    public Task<LedMap?> GetMapAsync(CancellationToken cancel = default) => Locked(() => _map);

    public Task SendMapAsync(LedMap map, CancellationToken cancel = default) => Locked(() =>
    {
        if (map.Count != _settings["leds"]) throw new ControllerException(ControllerProblem.Refused, "The map is for another number of LEDs.");
        _map = LedMap.FromFile(map.ToFile());
        return ++_rev;
    });

    public Task<byte[]> GetLiveAsync(CancellationToken cancel = default) => Task.FromResult(ColorsAt(Now));

    public Task<NetworkList> GetNetworksAsync(bool search = false, CancellationToken cancel = default) => Task.FromResult(new NetworkList
    {
        Networks = [new WifiNetwork("Home", -52, false), new WifiNetwork("Neighbours", -71, false), new WifiNetwork("Café", -80, true)],
    });

    public Task<WifiState> GetWifiAsync(CancellationToken cancel = default) => Locked(Wifi);

    private WifiState Wifi()
    {
        bool trying = Now < _wifi.Until;
        return new WifiState
        {
            State = trying ? JoinState.Connecting : _wifi.Name.Length > 0 ? JoinState.Connected : JoinState.Idle,
            Attempt = trying ? JoinState.Connecting : _wifi.Attempt, Name = _wifi.Name, Ip = trying || _wifi.Name.Length == 0 ? null : "192.168.0.24",
            Rssi = -52, Own = OwnNetwork.Off, OwnName = "Luminance-DEMO", OwnPassword = "",
        };
    }

    public Task JoinWifiAsync(string name, string password, CancellationToken cancel = default) =>
        Locked(() => _wifi = (name, JoinState.Connected, Now + TimeSpan.FromSeconds(2)));

    public Task SetClockAsync(DateTimeOffset now, CancellationToken cancel = default) => Task.CompletedTask;

    public Task ResetAsync(ResetTarget what, CancellationToken cancel = default) => Locked(() =>
    {
        if (what is ResetTarget.Wifi or ResetTarget.All) _wifi = ("", JoinState.Idle, default);
        if (what is ResetTarget.Layout or ResetTarget.All) _map = null;
        if (what is ResetTarget.Effects or ResetTarget.All)
        {
            foreach (EffectPlayer player in _players) player.Effect.InitialValues().CopyTo(player.Values, 0);
        }
        if (what == ResetTarget.All)
        {
            foreach ((string key, _, _, int initial) in Table)
            {
                if (key != "leds") _settings[key] = initial;
            }
            Array.Clear(_films);
        }
        UseFilms();
        return ++_rev;
    });

    public Task RestartAsync(CancellationToken cancel = default) => Task.CompletedTask;

    public Task<IScanLink> StartScanAsync(CancellationToken cancel = default) => Locked<IScanLink>(() =>
    {
        float full = Tree.Leds.Count * 55f / 3f, spare = _settings["supplyMa"] - 150f - Tree.Leds.Count;
        _link = new DemoScanLink(this, Tree.Leds.Count, (int)Math.Clamp(255f * spare / full, 1f, 255f));
        _scan.Clear();
        _scan.Add((Now, new byte[3 * Tree.Leds.Count]));
        return _link;
    });

    /// <returns>Since when the LEDs show it.</returns>
    /// <exception cref="ControllerException">Another scan has begun since.</exception>
    internal TimeSpan Show(DemoScanLink link, byte[] colors)
    {
        lock (_lock)
        {
            if (_link != link) throw new ControllerException(ControllerProblem.NoAnswer, "The scan has ended.");
            TimeSpan now = Now;
            _scan.Add((now, colors));
            if (_scan.Count > 100) _scan.RemoveRange(0, 50);
            return now;
        }
    }

    internal void End(DemoScanLink link)
    {
        lock (_lock)
        {
            if (_link != link) return;
            _link = null;
            _scan.Clear();
        }
    }

    private Task<T> Locked<T>(Func<T> action)
    {
        try
        {
            lock (_lock) return Task.FromResult(action());
        }
        catch (ControllerException e)
        {
            return Task.FromException<T>(e);
        }
    }

    public void Dispose()
    {
    }
}
