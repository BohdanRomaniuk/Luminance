using System.Numerics;

namespace Luminance.Core.Mapping;

/// <summary>A line of sight: a photograph shows an LED somewhere on it.</summary>
internal readonly record struct Ray(Vector3 From, Vector3 Way)
{
    public Vector3 At(float distance) => From + Way * distance;
}

/// <summary>The cone the string is wound round. The trunk is at x = z = 0.</summary>
/// <param name="Radius">At height 0.</param>
/// <param name="Slope">Change of the radius with the height, negative.</param>
internal readonly record struct Cone(float Radius, float Slope)
{
    public float RadiusAt(float y) => MathF.Max(Radius + Slope * y, 0f);

    /// <summary>
    /// Where a line enters and leaves the cone. If it passes by, both are the place closest to
    /// the trunk.
    /// </summary>
    public (float In, float Out) Meet(Ray ray)
    {
        (Vector3 o, Vector3 w) = (ray.From, ray.Way);
        float r = Radius + Slope * o.Y, s = Slope * w.Y;
        float a = w.X * w.X + w.Z * w.Z - s * s, b = o.X * w.X + o.Z * w.Z - r * s, c = o.X * o.X + o.Z * o.Z - r * r, d = b * b - a * c;
        if (a > 1e-6f && d > 0f)
        {
            float root = MathF.Sqrt(d), t0 = (-b - root) / a, t1 = (-b + root) / a;
            // The equation also describes a second cone, upside down above the tip.
            if (Radius + Slope * ray.At(t0).Y >= 0f && Radius + Slope * ray.At(t1).Y >= 0f) return (t0, t1);
        }
        float t = -(o.X * w.X + o.Z * w.Z) / MathF.Max(w.X * w.X + w.Z * w.Z, 1e-6f);
        return (t, t);
    }
}
