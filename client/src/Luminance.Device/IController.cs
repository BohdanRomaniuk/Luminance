using Luminance.Core.Films;
using Luminance.Core.Mapping;

namespace Luminance.Device;

/// <summary>Pictures for checking, shown for some seconds in place of the effect.</summary>
public enum TestPicture
{
    /// <summary>Back to the effect.</summary>
    None,

    /// <summary>A band of light that climbs the tree and then goes once round it.</summary>
    Band,

    /// <summary>One single LED.</summary>
    Led,

    /// <summary>The whole tree blinks slowly: this is the one.</summary>
    Identify,

    /// <summary>The first LED red, the second green, the third blue, the last one white.</summary>
    Order,
}

public enum ResetTarget
{
    Wifi,
    Layout,
    Effects,
    All,
}

/// <summary>An effect to be shown.</summary>
/// <param name="Key">Null: the present one.</param>
/// <param name="Values">Parameters to change; the others stay as they were.</param>
/// <param name="Text">For the effect "text".</param>
/// <param name="Reset">Back to the original values first.</param>
public sealed record EffectChoice(string? Key, IReadOnlyDictionary<string, int>? Values = null, string? Text = null, bool Reset = false);

/// <summary>
/// The controller of a tree. All requests throw a <see cref="ControllerException"/> if they fail.
/// </summary>
public interface IController : IDisposable
{
    /// <summary>Where it is reached: a number or name, with the port if it is not 80.</summary>
    string Address { get; }

    Task<ControllerStatus> GetStatusAsync(CancellationToken cancel = default);
    Task<ControllerSettings> GetSettingsAsync(CancellationToken cancel = default);

    /// <summary>Changes settings by their keys, "name" and "timeZone" among them.</summary>
    Task<ControllerSettings> ChangeSettingsAsync(IReadOnlyDictionary<string, string> changes, CancellationToken cancel = default);

    Task<EffectCatalogue> GetEffectsAsync(CancellationToken cancel = default);

    /// <returns>The new <see cref="ControllerStatus.Rev"/>.</returns>
    Task<int> ShowEffectAsync(EffectChoice choice, CancellationToken cancel = default);
    Task ShowTestAsync(TestPicture picture, int led = 0, int seconds = 10, CancellationToken cancel = default);

    /// <summary>The map of the tree, null if it has not been scanned.</summary>
    Task<LedMap?> GetMapAsync(CancellationToken cancel = default);
    Task SendMapAsync(LedMap map, CancellationToken cancel = default);

    /// <summary>The user's own pictures. Only a controller that has the effect "film" keeps any.</summary>
    Task<FilmList> GetFilmsAsync(CancellationToken cancel = default);

    /// <summary>The picture in one of the places, null if there is none.</summary>
    Task<Film?> GetFilmAsync(int slot, CancellationToken cancel = default);
    Task SendFilmAsync(int slot, Film film, CancellationToken cancel = default);
    Task DeleteFilmAsync(int slot, CancellationToken cancel = default);

    /// <summary>
    /// Shows a picture in place of the effect for some seconds, without keeping it. <see cref="ShowTestAsync"/> with
    /// <see cref="TestPicture.None"/> ends that.
    /// </summary>
    Task ShowDrawingAsync(Film film, int seconds = 60, CancellationToken cancel = default);

    /// <summary>The colours the LEDs show now: red, green, blue for each.</summary>
    Task<byte[]> GetLiveAsync(CancellationToken cancel = default);

    /// <param name="search">Look for networks again; the result comes with a later request.</param>
    Task<NetworkList> GetNetworksAsync(bool search = false, CancellationToken cancel = default);
    Task<WifiState> GetWifiAsync(CancellationToken cancel = default);

    /// <summary>Starts an attempt to join a home network. Its outcome is told by <see cref="GetWifiAsync"/>.</summary>
    Task JoinWifiAsync(string name, string password, CancellationToken cancel = default);

    Task SetClockAsync(DateTimeOffset now, CancellationToken cancel = default);
    Task ResetAsync(ResetTarget what, CancellationToken cancel = default);
    Task RestartAsync(CancellationToken cancel = default);

    /// <summary>Darkens the tree and gives the LEDs into the hands of the caller until the link is disposed of.</summary>
    Task<IScanLink> StartScanAsync(CancellationToken cancel = default);
}

/// <summary>The direct way to the LEDs during a scan.</summary>
public interface IScanLink : IAsyncDisposable
{
    int Leds { get; }

    /// <summary>Places for loaded pictures.</summary>
    int Pictures { get; }

    /// <summary>The highest value at which all LEDs may shine in one colour.</summary>
    int Level { get; }

    /// <summary>How bright red, green and blue are, 0 to <see cref="Level"/>.</summary>
    Task SetLevelsAsync(int red, int green, int blue, CancellationToken cancel = default);

    /// <summary>Loads a picture of two bits per LED, see <see cref="Core.Code.ScanSeries.Bits"/>.</summary>
    Task LoadAsync(int picture, byte[] bits, CancellationToken cancel = default);

    /// <summary>Shows a loaded picture. Returns as soon as all LEDs really show it.</summary>
    /// <returns>Since when they do, by the clock of the controller: only differences mean something.</returns>
    Task<TimeSpan> ShowAsync(int picture, CancellationToken cancel = default);
}
