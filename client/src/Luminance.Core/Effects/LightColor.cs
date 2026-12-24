namespace Luminance.Core.Effects;

/// <summary>Colour of one LED, 0 to 255 per channel, kept as fractions until the very last step.</summary>
public readonly record struct LightColor(float R, float G, float B)
{
    public static readonly LightColor Black = new(0, 0, 0);

    /// <summary>From 0xRRGGBB, the way colours are stored as settings.</summary>
    public static LightColor FromHex(int rgb) => new((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    public static LightColor operator *(LightColor c, float k) => new(c.R * k, c.G * k, c.B * k);

    /// <summary>Both colours together, held at what an LED can show.</summary>
    public static LightColor operator +(LightColor a, LightColor b) =>
        new(MathF.Min(a.R + b.R, 255f), MathF.Min(a.G + b.G, 255f), MathF.Min(a.B + b.B, 255f));

    public static LightColor Mix(LightColor a, LightColor b, float t) =>
        new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    internal static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

    /// <summary>0 below 0, 1 above 1, and an S-shaped curve in between.</summary>
    internal static float Smoothstep(float v)
    {
        v = Clamp01(v);
        return v * v * (3f - 2f * v);
    }
}
