using System.Numerics;

namespace Luminance.Core.Simulation;

/// <summary>
/// A Christmas tree with a string of LEDs that exists only in the computer. The string winds round
/// the tree as somebody would hang it: evenly, but not exactly, some LEDs deeper between the
/// branches than others.
/// </summary>
/// <remarks>
/// Lengths in metres; x to the right seen from the front, y up from the lowest branches, z towards the
/// viewer in front.
/// </remarks>
public sealed class VirtualTree
{
    private VirtualTree(float height, float radius, Vector3[] leds, Vector3[] facing)
    {
        Height = height;
        Radius = radius;
        Leds = leds;
        Facing = facing;
    }

    public float Height { get; }

    /// <summary>Of the lowest branches.</summary>
    public float Radius { get; }
    public IReadOnlyList<Vector3> Leds { get; }

    /// <summary>The direction in which each LED shines brightest.</summary>
    public IReadOnlyList<Vector3> Facing { get; }

    /// <param name="wire">Length of the wire from one LED to the next.</param>
    public static VirtualTree Create(int leds, int seed, float height = 1.8f, float radius = 0.55f, float wire = 0.10f)
    {
        var random = new Chance(seed);
        float slope = MathF.Sqrt(height * height + radius * radius);
        // The distance between two windings that uses up the string exactly at the top.
        float pitch = MathF.PI * radius * slope / (0.9f * leds * wire);
        float start = random.Next(0, MathF.Tau), sense = random.Next() < 0.5f ? -1f : 1f;
        float[] turned = random.Wavy(leds), raised = random.Wavy(leds), pushedIn = random.Wavy(leds);

        var places = new Vector3[leds];
        for (int i = 0; i < leds; ++i)
        {
            float y = height * (1f - MathF.Sqrt(1f - (i + 0.5f) / leds));
            float angle = start + sense * MathF.Tau * y * (slope / height) / pitch;
            angle += 0.03f * turned[i] / MathF.Max(RadiusAt(y), 0.08f);
            y = Math.Clamp(y + 0.035f * raised[i], 0f, height - 0.01f);
            float depth = Math.Clamp(0.15f + 0.10f * pushedIn[i], 0f, 0.5f), r = RadiusAt(y) * (1f - depth);
            places[i] = new Vector3(r * MathF.Sin(angle), y, r * MathF.Cos(angle));
        }

        // No two neighbours may be farther apart than the wire between them is long.
        for (int round = 0; round < 60; ++round)
        {
            for (int odd = 0; odd < 2; ++odd)
            {
                for (int i = odd; i + 1 < leds; i += 2)
                {
                    Vector3 way = places[i + 1] - places[i];
                    float length = way.Length();
                    if (length <= wire) continue;
                    Vector3 correction = way * ((length - wire) / length * 0.5f);
                    places[i] += correction;
                    places[i + 1] -= correction;
                }
            }
        }

        var facing = new Vector3[leds];
        for (int i = 0; i < leds; ++i)
        {
            var outwards = new Vector3(places[i].X, 0f, places[i].Z);
            outwards /= outwards.Length() + 1e-6f;
            facing[i] = Vector3.Normalize(0.7f * outwards + 0.7f * new Vector3(random.Normal(), random.Normal(), random.Normal()));
        }
        return new VirtualTree(height, radius, places, facing);

        float RadiusAt(float y) => radius * (1f - y / height);
    }

    /// <summary>
    /// How much of the tree lies between an LED and the camera: branches are thin at the outside
    /// and dense near the trunk.
    /// </summary>
    internal float Thickness(Vector3 led, Vector3 camera)
    {
        const float step = 0.02f;
        Vector3 way = Vector3.Normalize(camera - led);
        float sum = 0f;
        for (float t = 0.01f; t < 1.3f; t += step)
        {
            Vector3 p = led + way * t;
            if (p.Y <= 0f || p.Y >= Height) continue;
            float out01 = MathF.Sqrt(p.X * p.X + p.Z * p.Z) / MathF.Max(Radius * (1f - p.Y / Height), 1e-6f);
            if (out01 >= 1f) continue;
            sum += (1.5f + 7.5f * Math.Clamp((1f - out01) / 0.5f, 0f, 1f)) * step;
        }
        return sum;
    }
}
