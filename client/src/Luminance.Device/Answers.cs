using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Luminance.Core.Effects;
using Luminance.Core.Mapping;

namespace Luminance.Device;

/// <summary>What the tree is doing now.</summary>
public sealed record ControllerStatus
{
    /// <summary>Version of the interface, 1.</summary>
    public int Api { get; init; }

    /// <summary>Tells controllers apart: twelve hexadecimal digits.</summary>
    public string Id { get; init; } = "";

    /// <summary>The name the user gave the tree.</summary>
    public string Name { get; init; } = "";

    /// <summary>Its name in the network, without ".local".</summary>
    public string Host { get; init; } = "";
    public string Version { get; init; } = "";

    /// <summary>Rises with every change of a setting, an effect or an own picture, whoever makes it.</summary>
    public int Rev { get; init; }

    /// <summary>In seconds.</summary>
    public long Uptime { get; init; }
    public bool ClockSet { get; init; }
    public bool TimerWaiting { get; init; }
    public bool On { get; init; }

    /// <summary>Key of the effect.</summary>
    public string Effect { get; init; } = "";

    /// <summary>In percent.</summary>
    public int Brightness { get; init; }

    /// <summary>"none", or the picture shown in place of the effect: scan, band, led, identify, order, drawing.</summary>
    public string Showing { get; init; } = "none";
    public int Leds { get; init; }

    /// <summary>Identity of the map; 0 as long as the tree has not been scanned.</summary>
    public uint LayoutId { get; init; }
    public MapView LayoutDims { get; init; } = MapView.Guessed;

    [JsonPropertyName("mA")]
    public int Milliamps { get; init; }
    public int LimitMa { get; init; }

    /// <summary>Whether the picture is dimmed to spare the power supply.</summary>
    public bool Limited { get; init; }

    /// <summary>Pictures per second.</summary>
    public int Fps { get; init; }
    public WifiState Wifi { get; init; } = new();
}

[JsonConverter(typeof(SnakeCase<JoinState>))]
public enum JoinState
{
    Idle,
    Connecting,
    Connected,
    WrongPassword,

    /// <summary>No such network: wrong name, too far away, or 5 GHz only.</summary>
    NotFound,

    /// <summary>Joined, but the router gave no address.</summary>
    NoAddress,
    Failed,
}

[JsonConverter(typeof(SnakeCase<OwnNetwork>))]
public enum OwnNetwork
{
    Off,

    /// <summary>Without a password, for the set-up.</summary>
    Open,
    Protected,
}

/// <summary>The connection of the controller to the home network, and its own network.</summary>
public sealed record WifiState
{
    public JoinState State { get; init; }

    /// <summary>What became of the last attempt with a new name and password.</summary>
    public JoinState Attempt { get; init; }

    /// <summary>The home network, or the one being tried.</summary>
    public string Name { get; init; } = "";

    /// <summary>Address in the home network.</summary>
    public string? Ip { get; init; }

    /// <summary>Strength of the signal in dBm.</summary>
    public int? Rssi { get; init; }
    public OwnNetwork Own { get; init; }
    public string OwnName { get; init; } = "";

    /// <summary>Of the controller's own network. Only told when asked for the Wi-Fi alone.</summary>
    public string? OwnPassword { get; init; }
}

public sealed record WifiNetwork(string Name, int Rssi, bool Open);

public sealed record NetworkList
{
    /// <summary>Whether the search is still running.</summary>
    public bool Searching { get; init; }
    public IReadOnlyList<WifiNetwork> Networks { get; init; } = [];
}

/// <summary>All settings, each a whole number, and the two texts.</summary>
public sealed record ControllerSettings
{
    public int Rev { get; init; }
    public Dictionary<string, int> Values { get; init; } = [];

    /// <summary>Lowest and highest value of each setting.</summary>
    public Dictionary<string, int[]> Range { get; init; } = [];

    /// <summary>The orders of colours to choose from, by number.</summary>
    public IReadOnlyList<string> Orders { get; init; } = [];
    public IReadOnlyList<int> LedPins { get; init; } = [];
    public string Name { get; init; } = "";
    public string TimeZone { get; init; } = "";

    public int this[string key] => Values.GetValueOrDefault(key);
}

/// <summary>A slider, list or colour of an effect.</summary>
public sealed record ParamState
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";

    [JsonConverter(typeof(JsonStringEnumConverter<ParamKind>))]
    public ParamKind Kind { get; init; }
    public int Min { get; init; }
    public int Max { get; init; }
    public int Initial { get; init; }

    /// <summary>The names to choose from, separated by "|".</summary>
    public string? Options { get; init; }

    /// <summary>"%", "", or "/10" for a value counted in tenths.</summary>
    public string? Unit { get; init; }
    public int Value { get; init; }
}

public sealed record EffectState
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Group { get; init; } = "";

    /// <summary>The least a map must know for this effect: 1 nothing, 2 a view from the front.</summary>
    public int Dims { get; init; }
    public IReadOnlyList<ParamState> Params { get; init; } = [];
}

public sealed record PaletteState
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";

    /// <summary>Eight colours of six hexadecimal digits each, evenly spread.</summary>
    public string Colors { get; init; } = "";

    [JsonIgnore]
    public IReadOnlyList<LightColor> Stops =>
        [.. Enumerable.Range(0, Colors.Length / 6).Select(i => LightColor.FromHex(int.Parse(Colors.AsSpan(6 * i, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture)))];
}

/// <summary>The effects the controller knows, with their present values.</summary>
public sealed record EffectCatalogue
{
    public int Rev { get; init; }

    /// <summary>Of the effect "text".</summary>
    public string Text { get; init; } = "";
    public IReadOnlyList<PaletteState> Palettes { get; init; } = [];
    public IReadOnlyList<EffectState> Effects { get; init; } = [];
}

/// <summary>A picture of the user's own that the controller keeps.</summary>
/// <param name="Slot">Its place, from 0: the parameter "film" of the effect "film".</param>
/// <param name="Id">The same number means the same picture, see <see cref="Core.Films.Film.Id"/>.</param>
public sealed record FilmEntry(int Slot, uint Id, int Bytes, int Width, int Height, int Frames);

public sealed record FilmList
{
    public int Rev { get; init; }

    /// <summary>Places for pictures.</summary>
    public int Slots { get; init; }
    public IReadOnlyList<FilmEntry> Films { get; init; } = [];
}

/// <summary>What the controller says at the start of a scan.</summary>
/// <param name="Pictures">Places for loaded pictures.</param>
/// <param name="Level">The highest value at which all LEDs may shine in one colour.</param>
/// <param name="Silence">Seconds without a message after which the controller ends the scan.</param>
internal sealed record ScanOffer(int Leds, int Pictures, int Level, int Silence);

/// <summary>The answer to a change of an effect.</summary>
internal sealed record Changed(int Rev);

/// <summary>"wrong_password" for WrongPassword.</summary>
internal sealed class SnakeCase<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.SnakeCaseLower) where T : struct, Enum;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ControllerStatus))]
[JsonSerializable(typeof(ControllerSettings))]
[JsonSerializable(typeof(EffectCatalogue))]
[JsonSerializable(typeof(WifiState))]
[JsonSerializable(typeof(NetworkList))]
[JsonSerializable(typeof(FilmList))]
[JsonSerializable(typeof(ScanOffer))]
[JsonSerializable(typeof(Changed))]
internal sealed partial class Answers : JsonSerializerContext;
