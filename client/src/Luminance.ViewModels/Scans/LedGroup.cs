using Luminance.Core.Mapping;

namespace Luminance.ViewModels.Scans;

/// <summary>How the place of an LED has been found.</summary>
public enum LedKind
{
    Measured,

    /// <summary>Seen from one side only, so its depth is an estimate.</summary>
    OneSide,

    /// <summary>Not seen: placed between its neighbours on the string, or not even that.</summary>
    Between,
    ByHand,
    Off,
}

/// <summary>All LEDs of a map with the same kind of place.</summary>
/// <param name="Label">"240 measured".</param>
public sealed record LedGroup(LedKind Kind, int Count, string Label)
{
    public static LedKind KindOf(LedFlags flags) =>
        flags.HasFlag(LedFlags.Off) ? LedKind.Off
        : flags.HasFlag(LedFlags.ByHand) ? LedKind.ByHand
        : (flags & (LedFlags.Interpolated | LedFlags.Unknown)) != 0 ? LedKind.Between
        : flags.HasFlag(LedFlags.DepthGuessed) ? LedKind.OneSide
        : LedKind.Measured;

    /// <summary>The kinds there are on a map, the usual ones first.</summary>
    public static IReadOnlyList<LedGroup> Of(LedMap map) =>
        [.. map.Leds.ToArray().GroupBy(led => KindOf(led.Flags)).OrderBy(g => g.Key).Select(g => new LedGroup(g.Key, g.Count(), Name(g.Key, g.Count())))];

    private static string Name(LedKind kind, int count) => kind switch
    {
        LedKind.Measured => Text.Of("{0} measured", count),
        LedKind.OneSide => Text.Of("{0} seen from one side", count),
        LedKind.Between => Text.Of("{0} placed between neighbours", count),
        LedKind.ByHand => Text.Of("{0} moved by hand", count),
        _ => Text.Of("{0} switched off", count),
    };
}
