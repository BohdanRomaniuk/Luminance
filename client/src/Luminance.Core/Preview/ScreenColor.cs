using Luminance.Core.Effects;

namespace Luminance.Core.Preview;

/// <summary>
/// Shows on a screen how a colour looks on an LED. Half the current gives half the light on an LED, but not on a
/// screen; the same numbers would look much too dark and too strong there.
/// </summary>
public static class ScreenColor
{
    private const float Curve = 0.45f;

    /// <summary>The colour of a screen that looks like this one of an LED.</summary>
    public static LightColor Of(LightColor led) => new(Convert(led.R), Convert(led.G), Convert(led.B));

    private static float Convert(float v) => 255f * MathF.Pow(LightColor.Clamp01(v / 255f), Curve);

    /// <summary>A colour from its hue in turns, its strength (0 is white) and its brightness, all from 0 to 1.</summary>
    public static LightColor FromHue(float hue, float strength, float brightness)
    {
        float sixth = 6f * (hue - MathF.Floor(hue));
        return new LightColor(Channel(5f), Channel(3f), Channel(1f));

        float Channel(float n)
        {
            float k = (n + sixth) % 6f;
            return 255f * brightness * (1f - strength * Math.Clamp(Math.Min(k, 4f - k), 0f, 1f));
        }
    }

    /// <summary>The way back. A grey has no hue; then it is 0.</summary>
    public static (float Hue, float Strength, float Brightness) ToHue(LightColor color)
    {
        float most = Math.Max(color.R, Math.Max(color.G, color.B)), range = most - Math.Min(color.R, Math.Min(color.G, color.B));
        if (range <= 0f) return (0f, 0f, most / 255f);
        float sixth = most == color.R ? (color.G - color.B) / range : most == color.G ? 2f + (color.B - color.R) / range : 4f + (color.R - color.G) / range;
        return ((sixth < 0f ? sixth + 6f : sixth) / 6f, range / most, most / 255f);
    }

    /// <summary>0xRRGGBB.</summary>
    public static int ToHex(LightColor color) => Whole(color.R) << 16 | Whole(color.G) << 8 | Whole(color.B);

    private static int Whole(float v) => (int)MathF.Round(Math.Clamp(v, 0f, 255f));
}
