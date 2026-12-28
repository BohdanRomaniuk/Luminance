using static Luminance.Core.Effects.LightColor;

namespace Luminance.Core.Effects;

/// <summary>Chance and smooth noise, bit for bit as in the firmware (tree/noise.h).</summary>
internal static class Noise
{
    /// <summary>Mixes the bits of a number: neighbouring inputs give unrelated outputs.</summary>
    public static uint Hash(uint x)
    {
        unchecked
        {
            x ^= x >> 16;
            x *= 0x7feb352d;
            x ^= x >> 15;
            x *= 0x846ca68b;
            x ^= x >> 16;
            return x;
        }
    }

    /// <summary>A random number in 0..1 (never 1) that belongs to <paramref name="x"/>.</summary>
    public static float Chance(uint x) => (Hash(x) >> 8) * (1f / 16777216f);

    public static int FloorInt(float x)
    {
        int i = (int)x;
        return x < i ? i - 1 : i;
    }

    /// <summary>The part behind the decimal point, counted from the whole number below it.</summary>
    public static float Wrap01(float x) => x - FloorInt(x);

    /// <summary>Smooth random value in 0..1 that changes gradually with x, y and z.</summary>
    public static float At(float x, float y, float z, uint seed)
    {
        int ix = FloorInt(x), iy = FloorInt(y), iz = FloorInt(z);
        float tx = Smoothstep(x - ix), ty = Smoothstep(y - iy), tz = Smoothstep(z - iz);
        uint pattern = Hash(unchecked(seed + 0x9e3779b9));
        uint x0 = (uint)ix & 255, x1 = (uint)(ix + 1) & 255;
        uint y0 = ((uint)iy & 255) << 8, y1 = ((uint)(iy + 1) & 255) << 8;
        uint z0 = ((uint)iz & 255) << 16, z1 = ((uint)(iz + 1) & 255) << 16;

        float Corner(uint cell) => Hash(cell ^ pattern) >> 8;
        float Face(uint zz)
        {
            float a = Corner(x0 | y0 | zz), b = Corner(x1 | y0 | zz), c = Corner(x0 | y1 | zz), d = Corner(x1 | y1 | zz);
            float top = a + (b - a) * tx, bottom = c + (d - c) * tx;
            return top + (bottom - top) * ty;
        }

        float front = Face(z0), back = Face(z1);
        return (front + (back - front) * tz) * (1f / 16777216f);
    }
}
