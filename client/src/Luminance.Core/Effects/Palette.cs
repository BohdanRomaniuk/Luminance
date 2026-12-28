using static Luminance.Core.Effects.LightColor;

namespace Luminance.Core.Effects;

/// <summary>A set of colours that can be chosen for most effects (tree/palettes.h in the firmware).</summary>
public sealed class Palette
{
    /// <summary>A colour at a place between 0 and 1.</summary>
    private readonly record struct Stop(float At, float R, float G, float B)
    {
        public LightColor Color => new(R, G, B);
    }

    private readonly Stop[] _stops;
    private readonly bool _joinsUp;

    private Palette(string key, string name, bool joinsUp, Stop[] stops)
    {
        Key = key;
        Name = name;
        _joinsUp = joinsUp;
        _stops = stops;
    }

    public string Key { get; }
    public string Name { get; }

    /// <summary>The colour at a place between 0 (one end) and 1 (the other end).</summary>
    public LightColor At(float x)
    {
        if (x <= _stops[0].At) return _stops[0].Color;
        for (int i = 1; i < _stops.Length; ++i)
        {
            Stop a = _stops[i - 1], b = _stops[i];
            if (x <= b.At) return Mix(a.Color, b.Color, (x - a.At) * (1f / (b.At - a.At)));
        }
        return _stops[^1].Color;
    }

    /// <summary>
    /// Round and round without a jump. A palette whose two ends do not match is run through
    /// forwards and then backwards.
    /// </summary>
    public LightColor Cycle(float x)
    {
        float f = Noise.Wrap01(x);
        return _joinsUp ? At(f) : At(f < 0.5f ? 2f * f : 2f - 2f * f);
    }

    /// <summary>In the order of their numbers, which are stored as settings.</summary>
    public static IReadOnlyList<Palette> All { get; } =
    [
        new("rainbow", "Rainbow", true,
        [
            new(0.0f / 16f, 255, 0, 0), new(1.0f / 16f, 213, 42, 0), new(2.0f / 16f, 171, 85, 0),
            new(3.0f / 16f, 171, 127, 0), new(4.0f / 16f, 171, 171, 0), new(5.0f / 16f, 86, 213, 0),
            new(6.0f / 16f, 0, 255, 0), new(7.0f / 16f, 0, 213, 42), new(8.0f / 16f, 0, 171, 85),
            new(9.0f / 16f, 0, 86, 170), new(10.0f / 16f, 0, 0, 255), new(11.0f / 16f, 42, 0, 213),
            new(12.0f / 16f, 85, 0, 171), new(13.0f / 16f, 127, 0, 129), new(14.0f / 16f, 171, 0, 85),
            new(15.0f / 16f, 213, 0, 43), new(16.0f / 16f, 255, 0, 0)
        ]),
        new("party", "Party", true,
        [
            new(0.0f / 16f, 85, 0, 171), new(1.0f / 16f, 132, 0, 124), new(2.0f / 16f, 181, 0, 75),
            new(3.0f / 16f, 229, 0, 27), new(4.0f / 16f, 232, 23, 0), new(5.0f / 16f, 184, 71, 0),
            new(6.0f / 16f, 171, 119, 0), new(7.0f / 16f, 171, 171, 0), new(8.0f / 16f, 171, 85, 0),
            new(9.0f / 16f, 221, 34, 0), new(10.0f / 16f, 242, 0, 14), new(11.0f / 16f, 194, 0, 62),
            new(12.0f / 16f, 143, 0, 113), new(13.0f / 16f, 95, 0, 161), new(14.0f / 16f, 47, 0, 208),
            new(15.0f / 16f, 0, 7, 249), new(16.0f / 16f, 85, 0, 171)
        ]),
        new("christmas", "Christmas", true,
        [
            new(0.0f, 255, 0, 8), new(0.10f, 255, 0, 8), new(0.25f, 255, 110, 0), new(0.45f, 0, 170, 16),
            new(0.58f, 0, 170, 16), new(0.75f, 255, 170, 90), new(0.84f, 255, 170, 90), new(1.0f, 255, 0, 8)
        ]),
        new("candycane", "Red and white", true,
        [
            new(0.0f, 255, 0, 12), new(0.36f, 255, 0, 12), new(0.5f, 255, 190, 130), new(0.86f, 255, 190, 130),
            new(1.0f, 255, 0, 12)
        ]),
        new("emerald", "Emerald", false,
        [
            new(0.0f, 97, 255, 1), new(101.0f / 255f, 47, 133, 1), new(178.0f / 255f, 16, 64, 2),
            new(1.0f, 8, 50, 4)
        ]),
        new("sunset", "Sunset", false,
        [
            new(0.0f, 120, 0, 0), new(22.0f / 255f, 179, 22, 0), new(51.0f / 255f, 255, 104, 0),
            new(85.0f / 255f, 167, 22, 18), new(135.0f / 255f, 100, 0, 103), new(198.0f / 255f, 16, 0, 130),
            new(1.0f, 0, 0, 160)
        ]),
        new("pinksplash", "Pink splash", false,
        [
            new(0.0f, 229, 1, 1), new(0.18f, 242, 4, 63), new(0.42f, 255, 12, 255), new(0.50f, 249, 81, 252),
            new(0.58f, 255, 11, 235), new(0.82f, 244, 5, 68), new(1.0f, 232, 1, 5)
        ]),
        new("landscape", "Landscape", false,
        [
            new(0.0f, 15, 115, 5), new(0.30f, 79, 213, 1), new(0.42f, 126, 211, 47), new(0.62f, 188, 209, 247),
            new(0.72f, 144, 182, 205), new(0.86f, 59, 117, 250), new(1.0f, 1, 37, 192)
        ]),
        new("lagoon", "Lagoon", false,
        [
            new(0.0f, 0, 0, 255), new(63.0f / 255f, 0, 55, 255), new(127.0f / 255f, 0, 255, 255),
            new(191.0f / 255f, 42, 255, 45), new(1.0f, 255, 255, 0)
        ]),
        new("violet", "Violet", false,
        [
            new(0.0f, 247, 176, 247), new(48.0f / 255f, 255, 136, 255), new(89.0f / 255f, 220, 29, 226),
            new(160.0f / 255f, 7, 82, 178), new(216.0f / 255f, 1, 124, 109), new(1.0f, 1, 124, 109)
        ]),
        new("northern", "Northern lights", false,
        [
            new(0.0f, 0, 24, 40), new(0.28f, 0, 130, 60), new(0.52f, 40, 255, 100), new(0.75f, 0, 160, 150),
            new(1.0f, 96, 16, 170)
        ]),
        new("frost", "Frost", false,
        [
            new(0.0f, 0, 0, 139), new(0.45f, 0, 0, 255), new(0.72f, 135, 206, 235), new(0.86f, 173, 216, 230),
            new(1.0f, 255, 255, 255)
        ]),
        new("fire", "Fire", false,
        [
            new(0.0f, 0, 0, 0), new(0.25f, 110, 8, 0), new(0.5f, 235, 50, 0), new(0.75f, 255, 130, 8),
            new(1.0f, 255, 215, 120)
        ]),
        new("candle", "Candle", false,
        [
            new(0.0f, 120, 30, 2), new(0.4f, 255, 90, 10), new(0.75f, 255, 140, 40), new(1.0f, 255, 190, 110)
        ]),
        new("blueyellow", "Blue and yellow", true,
        [
            new(0.0f, 0, 64, 220), new(0.40f, 0, 64, 220), new(0.5f, 255, 170, 0), new(0.90f, 255, 170, 0),
            new(1.0f, 0, 64, 220)
        ])
    ];
}
