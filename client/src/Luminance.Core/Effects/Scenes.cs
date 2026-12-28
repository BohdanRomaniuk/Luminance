using Luminance.Core.Films;
using Luminance.Core.Mapping;
using static System.MathF;
using static Luminance.Core.Effects.LightColor;
using static Luminance.Core.Effects.Noise;

namespace Luminance.Core.Effects;

// Line for line the same calculations as tree/effects.cpp in the firmware, where the rules the
// effects follow are explained. After a change here or there both must give shared/effects.txt.

internal static class Tools
{
    public const float Tau = 6.28318530718f, Pi = 3.14159265359f;
    public const float Golden = 0.61803399f;    // steps of this size through a palette never repeat soon
    public const uint Mixer = 0x9E3779B9;       // spreads small numbers over all bits before hashing

    /// <summary>Repeating events are numbered; the numbers start again after <paramref name="count"/>.</summary>
    public static (uint Number, float Passed) CycleAt(float phase, uint count)
    {
        int whole = FloorInt(phase);
        return (unchecked((uint)(whole + (int)count)) % count, phase - whole);
    }

    /// <summary>1 inside a stripe, 0 outside; everything in shares of the distance between two.</summary>
    public static float Stripe(float q, float half, float perSoft) => Smoothstep((half - Abs(Wrap01(q) - 0.5f)) * perSoft + 0.5f);

    /// <summary>An LED with a usable position, picked by a random number.</summary>
    public static LedPosition PickLed(LedMap map, uint dice, float lowest)
    {
        uint leds = (uint)map.Count;
        for (uint i = 0; i < 12; ++i)
        {
            LedPosition led = map[(int)(Hash(unchecked(dice + i * Mixer)) % leds)];
            if ((led.Flags & (LedFlags.Unknown | LedFlags.Off)) == 0 && led.Y >= lowest) return led;
        }
        return map[(int)(dice % leds)];
    }

    /// <summary>Draws a random number that belongs to an event of an LED, a flake, a rocket ...</summary>
    public static uint Dice(uint of, uint number) => Hash(of ^ unchecked(number * Mixer));
}

/// <summary>A ball or a growing sphere of light somewhere in the tree.</summary>
internal readonly record struct Ball(float X, float Y, float Z, float Size, LightColor Color, float PerWidth)
{
    public float Distance2(in LedPosition p)
    {
        float dx = p.X - X, dy = p.Y - Y, dz = p.Z - Z;
        return dx * dx + dy * dy + dz * dz;
    }

    public static float PerWidthOf(float size, float width) => 1f / ((2f * size + width) * width);
}

// ---------------------------------------------------------------- colours

internal sealed class Solid(FrameInfo f) : Scene
{
    private readonly LightColor _color = f.Color(1) * (1f - 0.92f * f.Percent(2) * (0.5f - 0.5f * Cos(Tools.Tau * f.T * (1f / 8f))));

    public override LightColor At(in LedPosition p) => _color;
}

internal sealed class Gradient(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly int _direction = f.Param[2];
    private readonly float _spread = f.Percent(3), _shift = f.T * (1f / 16f), _perRadius = f.PerRadius;

    public override LightColor At(in LedPosition p)
    {
        float q = _direction switch
        {
            1 => Abs(2f * p.Turn - 1f),
            2 => 0.5f + 0.5f * p.X * _perRadius,
            3 => p.Radius * _perRadius,
            _ => p.Height,
        };
        return _palette.Cycle(q * _spread - _shift);
    }
}

internal sealed class Flag(FrameInfo f) : Scene
{
    private const float PerEdge = 1f / 0.12f;
    private readonly LightColor _top = f.Color(1), _second = f.Color(2), _third = f.Color(3);
    private readonly float _bands = f.Param[4], _wave = 0.12f * f.Percent(5), _shift = f.T * (1f / 4f);

    public override LightColor At(in LedPosition p)
    {
        float y = p.Y + _wave * Sin(Tools.Tau * (p.X * 0.9f - _shift));
        float q = (1f - y) * _bands;
        LightColor top = Mix(_top, _second, Smoothstep((q - 1f) * PerEdge + 0.5f));
        return _bands > 2.5f ? Mix(top, _third, Smoothstep((q - 2f) * PerEdge + 0.5f)) : top;
    }
}

// ---------------------------------------------------------------- turning

internal sealed class CandyCane(FrameInfo f) : Scene
{
    private readonly LightColor _stripe = f.Color(1), _ground = f.Color(2);
    private readonly float _arms = f.Param[3], _turns = f.Param[4] * 0.1f, _half = 0.5f * f.Percent(5),
        _perSoft = 1f / f.Percent(6), _shift = f.T * (1f / 8f);

    public override LightColor At(in LedPosition p) =>
        Mix(_ground, _stripe, Tools.Stripe(_arms * p.Turn + _turns * p.Height - _shift, _half, _perSoft));
}

internal sealed class RainbowSpiral(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly float _arms = f.Param[2], _turns = f.Param[3] * 0.1f, _shift = f.T * (1f / 8f);

    public override LightColor At(in LedPosition p) => _palette.Cycle(_arms * p.Turn + _turns * p.Height - _shift);
}

internal sealed class DoubleHelix(FrameInfo f) : Scene
{
    private readonly LightColor _climbing = f.Color(1), _sinking = f.Color(2), _ground = f.Color(3);
    private readonly float _arms = f.Param[4], _turns = f.Param[5] * 0.1f, _half = 0.5f * f.Percent(6),
        _perSoft = 1f / (0.5f * f.Percent(6) + 0.03f), _shift = f.T * (1f / 8f);

    public override LightColor At(in LedPosition p)
    {
        float around = _arms * p.Turn, up = _turns * p.Height;
        float climbing = Tools.Stripe(around + up - _shift, _half, _perSoft);
        float sinking = Tools.Stripe(around - up - _shift, _half, _perSoft);
        return _ground + (_climbing * climbing + _sinking * sinking);
    }
}

internal sealed class Lighthouse(FrameInfo f) : Scene
{
    private readonly LightColor _beam = f.Color(1), _ground = f.Color(2);
    private readonly float _beams = f.Param[3], _perTail = 1f / f.Percent(4), _shift = f.T * (1f / 4f);

    public override LightColor At(in LedPosition p)
    {
        float lag = Wrap01(_shift - _beams * p.Turn);
        float tail = Clamp01(1f - lag * _perTail);
        float front = Clamp01(1f - (1f - lag) * 20f);
        return Mix(_ground, _beam, Max(tail * tail, front));
    }
}

// ---------------------------------------------------------------- moving

internal sealed class ColorWaves(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly float _waves = f.Param[2] * 0.1f, _spread = f.Percent(3), _twist = f.Param[4], _colors = f.T * (1f / 32f),
        _light = f.T * (1f / 16f), _perRadius = f.PerRadius;

    public override LightColor At(in LedPosition p)
    {
        float across = p.X * _perRadius, twist = _twist * p.Turn;
        LightColor color = _palette.Cycle(p.Height * _spread + across * 0.08f - _colors + twist);
        float wave = 0.5f + 0.5f * Sin(Tools.Tau * (p.Height * _waves - _light + twist) + across * 0.6f);
        return color * (0.4f + 0.6f * wave * wave);
    }
}

/// <summary>What the two wiping effects share: the new and the old colour.</summary>
internal readonly record struct Wipe(uint Number, float Passed, LightColor New, LightColor Old)
{
    private const uint Count = 1024;    // in 4096 s

    public static Wipe At(float t, Palette palette)
    {
        (uint number, float passed) = Tools.CycleAt(t * (1f / 4f), Count);
        return new Wipe(number, passed, palette.Cycle(number * Tools.Golden),
            palette.Cycle((number + Count - 1) % Count * Tools.Golden));
    }
}

internal sealed class ColorWipe : Scene
{
    private readonly Wipe _wipe;
    private readonly int _direction;
    private readonly float _perSoft, _front, _perRadius;

    public ColorWipe(FrameInfo f)
    {
        float soft = f.Percent(3);
        _wipe = Wipe.At(f.T, f.Palette(1));
        _direction = f.Param[2];
        _perSoft = 1f / soft;
        _front = -0.5f * soft + _wipe.Passed * (1f + soft);
        _perRadius = f.PerRadius;
    }

    public override LightColor At(in LedPosition p)
    {
        float q = _direction switch
        {
            1 => 1f - p.Height,
            2 => 0.5f + 0.5f * p.X * _perRadius,
            3 => Wrap01(p.Turn + 0.5f),
            _ => p.Height,
        };
        return Mix(_wipe.Old, _wipe.New, Smoothstep((_front - q) * _perSoft + 0.5f));
    }
}

internal sealed class RisingRings(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly bool _noGaps = f.Param[3] >= 100;
    private readonly float _count = f.Param[2], _half = 0.5f * f.Percent(3), _perSoft = 1f / f.Percent(4), _shift = f.T * (1f / 2f);

    public override LightColor At(in LedPosition p)
    {
        float q = _count * p.Height - _shift;
        uint ring = (uint)FloorInt(q) & 2047;
        LightColor color = _palette.Cycle(ring * Tools.Golden);
        return _noGaps ? color : color * Tools.Stripe(q, _half, _perSoft);
    }
}

internal sealed class Ripples : Scene
{
    private readonly Ball[] _balls = new Ball[3];

    public Ripples(FrameInfo f)
    {
        Palette palette = f.Palette(1);
        float width = Max(f.Percent(3), 1.3f * f.Map.Spacing);
        for (uint i = 0; i < _balls.Length; ++i)
        {
            (uint number, float passed) = Tools.CycleAt(f.T * (1f / 4f) + i * (1f / 3f), 1024);
            uint dice = Tools.Dice(f.Seed, number * 3 + i);
            LedPosition centre = Tools.PickLed(f.Map, dice, 0f);
            float left = 1f - passed, begun = Clamp01(passed * 12f), size = passed * f.Percent(2);
            _balls[i] = new Ball(centre.X, centre.Y, centre.Z, size, palette.Cycle(Chance(dice)) * (left * left * begun),
                Ball.PerWidthOf(size, width));
        }
    }

    public override LightColor At(in LedPosition p)
    {
        LightColor color = Black;
        foreach (Ball b in _balls)
        {
            float light = 1f - Abs(b.Distance2(p) - b.Size * b.Size) * b.PerWidth;
            if (light > 0f) color += b.Color * light;
        }
        return color;
    }
}

internal sealed class SweepingPlane : Scene
{
    private readonly Wipe _wipe;
    private readonly float _x, _y, _z, _front, _perSoft;

    public SweepingPlane(FrameInfo f)
    {
        float soft = f.Percent(2);
        _wipe = Wipe.At(f.T, f.Palette(1));
        uint dice = Tools.Dice(f.Seed, _wipe.Number);
        float around = Tools.Tau * Chance(dice), up = Tools.Pi * 0.8f * (Chance(dice + 1) - 0.5f);
        _x = Cos(up) * Sin(around);
        _y = Sin(up);
        _z = Cos(up) * Cos(around);
        float lowest = 1e9f, highest = -1e9f;
        foreach (LedPosition p in f.Map.Leds)
        {
            if (!p.Known) continue;
            float at = p.X * _x + p.Y * _y + p.Z * _z;
            lowest = Min(lowest, at);
            highest = Max(highest, at);
        }
        _front = lowest - 0.5f * soft + _wipe.Passed * (highest - lowest + soft);
        _perSoft = 1f / soft;
    }

    public override LightColor At(in LedPosition p) =>
        Mix(_wipe.Old, _wipe.New, Smoothstep((_front - (p.X * _x + p.Y * _y + p.Z * _z)) * _perSoft + 0.5f));
}

// ---------------------------------------------------------------- nature

internal sealed class Snowfall : Scene
{
    private readonly LightColor _flake, _ground;
    private readonly (float X, float Y, float Z)[] _flakes;
    private readonly float _perSize2;

    public Snowfall(FrameInfo f)
    {
        _flake = f.Color(1);
        _ground = f.Color(2);
        _flakes = new (float, float, float)[f.Param[3]];
        for (uint i = 0; i < _flakes.Length; ++i)
        {
            uint flake = Hash(i ^ f.Seed);
            uint falls = 500 + (flake & 255);
            (uint number, float passed) = Tools.CycleAt(f.T * falls * (1f / 4096f) + Chance(flake), falls);
            uint dice = Tools.Dice(flake, number);
            float y = 1.15f - 1.3f * passed;
            float angle = Tools.Tau * Chance(dice) + 0.4f * Sin(Tools.Tau * passed);
            float r = f.Map.RadiusAt(y);
            _flakes[i] = (r * Sin(angle), y, r * Cos(angle));
        }
        float size = Max(f.Percent(4), 1.2f * f.Map.Spacing);
        _perSize2 = 1f / (size * size);
    }

    public override LightColor At(in LedPosition p)
    {
        float light = 0f;
        foreach ((float x, float y, float z) in _flakes)
        {
            float dy = p.Y - y, near = 1f - dy * dy * _perSize2;
            if (near <= 0f) continue;
            float dx = p.X - x, dz = p.Z - z, k = near - (dx * dx + dz * dz) * _perSize2;
            if (k > 0f) light += k * k;
        }
        return Mix(_ground, _flake, Clamp01(light));
    }
}

internal sealed class MeteorShower(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly float _columns = f.Param[2], _tail = f.Percent(3), _perTail = 1f / f.Percent(3), _t = f.T;
    private readonly uint _seed = f.Seed;

    public override LightColor At(in LedPosition p)
    {
        float q = p.Turn * _columns;
        uint column = Hash(((uint)FloorInt(q) + 1) ^ _seed);
        uint falls = 1000 + (column & 511);
        (uint number, float passed) = Tools.CycleAt(_t * falls * (1f / 4096f) + Chance(column), falls);
        float above = p.Height - (1.1f - 1.7f * passed);
        float light = 0f;
        if (above >= 0f && above < _tail)
        {
            light = 1f - above * _perTail;
            light *= light;
        }
        else if (above is < 0f and > -0.05f)
        {
            light = 1f + above * 20f;
        }
        if (light <= 0f) return Black;
        float edge = 1f - Abs(2f * Wrap01(q) - 1f);
        return _palette.Cycle(0.2f + 0.3f * Chance(Tools.Dice(column, number))) * (light * Smoothstep(edge * 1.6f));
    }
}

internal sealed class Fire(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly float _cooling = 1.25f / f.Percent(2), _detail = f.Param[3], _broad = f.T * 1.5f, _fine = f.T * 3f,
        _drift = f.T * 0.25f;
    private readonly uint _seed = f.Seed;

    public override LightColor At(in LedPosition p)
    {
        float x = p.X * _detail, y = p.Y * _detail * 0.6f, z = p.Z * _detail;
        float broad = Noise.At(x, y - _broad, z + _drift, _seed);
        float fine = Noise.At(x * 2.1f, y * 2.1f - _fine, z * 2.1f, _seed + 1);
        float heat = 1f + 1.2f * (broad - 0.5f) + 0.7f * (fine - 0.5f) - p.Height * _cooling;
        return _palette.At(Clamp01(heat));
    }
}

internal sealed class Aurora(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly float _curtains = f.Param[2] * 0.9f, _a = f.T * 0.125f, _b = f.T * 0.0625f;
    private readonly uint _seed = f.Seed;

    public override LightColor At(in LedPosition p)
    {
        float x = p.X * _curtains, z = p.Z * _curtains;
        float a = Noise.At(x + _a, p.Y * 0.9f + _b, z, _seed);
        float b = Noise.At(p.X * 1.5f, p.Y * 1.3f - _a, p.Z * 1.5f + _b, _seed + 1);
        float curtain = Smoothstep(1f - 6f * Abs(a - 0.5f));
        float foot = Clamp01(0.25f + p.Height * 5f), fade = 1f - 0.45f * p.Height;
        return _palette.At(Clamp01(0.15f + 0.65f * p.Height + 0.9f * (b - 0.5f))) * (0.07f + 0.93f * curtain * foot * fade);
    }
}

internal sealed class Lava(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly float _perSize = 100f / f.Param[2], _shift = f.T * 0.125f;
    private readonly uint _seed = f.Seed;

    public override LightColor At(in LedPosition p)
    {
        float x = p.X * _perSize, y = p.Y * _perSize, z = p.Z * _perSize;
        float broad = Noise.At(x + _shift, y - _shift, z, _seed);
        float fine = Noise.At(x * 1.9f - _shift, y * 1.7f + 37f, z * 1.9f, _seed + 1);
        return _palette.At(Clamp01((0.65f * broad + 0.35f * fine - 0.5f) * 2.4f + 0.5f));
    }
}

// ---------------------------------------------------------------- sparkle

internal sealed class Twinkle(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly LightColor _ground = f.Color(2);
    private readonly float _density = f.Percent(3), _glows = f.T * (640f / 4096f);
    private readonly uint _seed = f.Seed;

    public override LightColor At(in LedPosition p)
    {
        uint bulb = Hash(unchecked((uint)p.Index * 4099) ^ _seed);
        (uint number, float passed) = Tools.CycleAt(_glows + Chance(bulb), 640);
        uint dice = Tools.Dice(bulb, number);
        if ((dice >> 8) * (1f / 16777216f) >= _density) return _ground;
        float rise = Sin(Tools.Pi * passed);
        return Mix(_ground, _palette.Cycle(Chance(dice)), rise * rise);
    }
}

internal sealed class Glitter(FrameInfo f) : Scene
{
    private readonly Palette _palette = f.Palette(1);
    private readonly LightColor _spark = f.Color(2);
    private readonly float _rate = f.Percent(3), _ground = f.Percent(4), _sparks = f.T * 2f, _shift = f.T * (1f / 32f);
    private readonly uint _seed = f.Seed;

    public override LightColor At(in LedPosition p)
    {
        LightColor ground = _palette.Cycle(p.Height * 0.5f - _shift) * _ground;
        uint bulb = Hash(unchecked((uint)p.Index * 4099) ^ _seed);
        (uint number, float passed) = Tools.CycleAt(_sparks + Chance(bulb), 8192);
        if (Chance(bulb ^ unchecked(number * Tools.Mixer)) >= _rate) return ground;
        float left = 1f - passed;
        return Mix(ground, _spark, left * left);
    }
}

internal sealed class Fireworks : Scene
{
    private const float Launch = 0.3f;    // share of its time a rocket needs to rise
    private readonly Ball[] _balls = new Ball[2];

    public Fireworks(FrameInfo f)
    {
        Palette palette = f.Palette(1);
        float width = Max(1.4f * f.Map.Spacing, 0.09f);
        for (uint i = 0; i < _balls.Length; ++i)
        {
            (uint number, float shot) = Tools.CycleAt(f.T * (1f / 4f) + i * 0.5f, 1024);
            uint dice = Tools.Dice(f.Seed, number * 2 + i);
            LedPosition target = Tools.PickLed(f.Map, dice, 0.5f);
            if (shot < Launch)
            {
                float rise = shot * (1f / Launch), y = target.Y * rise * (2f - rise);
                float reach = f.Map.RadiusAt(y), angle = Tools.Tau * target.Turn;
                _balls[i] = new Ball(reach * Sin(angle), y, reach * Cos(angle), 0f,
                    new LightColor(200, 120, 50) * Clamp01(rise * 8f), Ball.PerWidthOf(0f, width));
            }
            else
            {
                float passed = (shot - Launch) * (1f / (1f - Launch)), left = 1f - passed;
                float size = f.Percent(2) * (1f - left * left * left);
                LightColor color = Mix(new LightColor(255, 235, 200), palette.Cycle(Chance(dice)), Clamp01(passed * 6f));
                _balls[i] = new Ball(target.X, target.Y - 0.12f * passed * passed, target.Z, size, color * (left * left),
                    Ball.PerWidthOf(size, width));
            }
        }
    }

    public override LightColor At(in LedPosition p)
    {
        LightColor color = Black;
        foreach (Ball b in _balls)
        {
            float d = b.Distance2(p) - b.Size * b.Size;
            if (d < 0f) d *= 0.6f;    // the inside of the sphere keeps some light
            float light = 1f - Abs(d) * b.PerWidth;
            if (light > 0f) color += b.Color * light;
        }
        return color;
    }
}

// ---------------------------------------------------------------- pictures

/// <summary>Something flat laid on the front of the tree or round it.</summary>
internal abstract class FlatScene(FrameInfo f, FlatScene.Sides sides, float turned) : Scene
{
    /// <summary>
    /// From where a picture can be seen. Small copies side by side would melt into a band, so for "all sides" it
    /// stays large and turns slowly: everybody has it straight ahead twice in a turn.
    /// </summary>
    public enum Sides
    {
        FrontAndBack,
        FrontOnly,
        Around,
        AllSides,
    }

    private readonly bool _hasBack = (int)f.Map.View > 2 || sides == Sides.AllSides, _scanned = (int)f.Map.View > 1;
    private readonly float _middleRadius = f.Map.RadiusAt(0.5f), _cos = Cos(Tools.Tau * turned), _sin = Sin(Tools.Tau * turned);

    /// <summary>Colour at a place in heights of the tree: u to the right, v up.</summary>
    protected abstract LightColor ColorAt(float u, float v);

    public override LightColor At(in LedPosition p)
    {
        if (!p.Known && _scanned) return Black;    // sharp pictures: no guessed places
        if (sides == Sides.Around) return ColorAt((Wrap01(p.Turn - turned + 0.5f) - 0.5f) * Tools.Tau * _middleRadius, p.Y);
        float x = p.X * _cos - p.Z * _sin, z = p.X * _sin + p.Z * _cos;
        bool back = _hasBack && z < 0f;
        return back && sides == Sides.FrontOnly ? Black : ColorAt(back ? -x : x, p.Y);
    }

    /// <summary>For a picture laid with its turn: how far it has come round the tree by now.</summary>
    protected static float TurnedAt(FrameInfo f, int sides) => (Sides)sides == Sides.AllSides ? Wrap01(f.T * (1f / 16f)) : 0f;
}

/// <summary>A picture in one colour on its ground.</summary>
internal abstract class Stencil(FrameInfo f, FlatScene.Sides sides, float turned) : FlatScene(f, sides, turned)
{
    /// <summary>0 or 1 for a point of the picture; 0 outside.</summary>
    protected abstract float Point(int column, int row);

    /// <summary>Blended from the four nearest points.</summary>
    protected float Sample(float column, float row)
    {
        float c = column - 0.5f, r = row - 0.5f;
        int c0 = FloorInt(c), r0 = FloorInt(r);
        float tc = c - c0;
        float top = Point(c0, r0), bottom = Point(c0, r0 + 1);
        top += (Point(c0 + 1, r0) - top) * tc;
        bottom += (Point(c0 + 1, r0 + 1) - bottom) * tc;
        return top + (bottom - top) * (r - r0);
    }
}

internal sealed class Picture : Stencil
{
    private const int Points = 16;

    // 16 x 16 points, one number per row from the top, highest bit on the left.
    private static readonly ushort[][] Pictures =
    [
        // heart
        [0x0000, 0x3C3C, 0x7E7E, 0x7E7E, 0xFFFF, 0xFFFF, 0xFFFF, 0x7FFE, 0x3FFC, 0x1FF8, 0x0FF0, 0x07E0, 0x03C0, 0x0180, 0x0000, 0x0000],
        // star
        [0x0180, 0x0180, 0x03C0, 0x03C0, 0x07E0, 0xFFFF, 0xFFFF, 0x7FFE, 0x1FF8, 0x1FF8, 0x3FFC, 0x3FFC, 0x7E7E, 0x781E, 0xE007, 0x0000],
        // snowflake
        [0x0180, 0x0180, 0x0180, 0x6186, 0x718E, 0x7DBE, 0x1FF8, 0x07E0, 0x07E0, 0x1FF8, 0x7DBE, 0x718E, 0x6186, 0x0180, 0x0180, 0x0180],
        // tree
        [0x0180, 0x03C0, 0x07E0, 0x0FF0, 0x07E0, 0x0FF0, 0x1FF8, 0x3FFC, 0x0FF0, 0x1FF8, 0x3FFC, 0x7FFE, 0xFFFF, 0x0180, 0x0180, 0x0000],
        // smiley
        [0x0FF0, 0x3FFC, 0x7FFE, 0x7FFE, 0xF3CF, 0xE187, 0xE187, 0xF3CF, 0xFFFF, 0xFFFF, 0xE007, 0xE007, 0x700E, 0x7C3E, 0x3FFC, 0x0FF0],
        // bell
        [0x0180, 0x07E0, 0x0FF0, 0x0FF0, 0x1FF8, 0x1FF8, 0x1FF8, 0x1FF8, 0x3FFC, 0x3FFC, 0x7FFE, 0xFFFF, 0xFFFF, 0x03C0, 0x03C0, 0x0000],
    ];

    private readonly ushort[] _rows;
    private readonly LightColor _color, _ground;
    private readonly float _points, _height;

    public Picture(FrameInfo f) : base(f, (Sides)f.Param[7], TurnedAt(f, f.Param[7]))
    {
        _rows = Pictures[f.Param[1]];
        _color = f.Color(2);
        _ground = f.Color(3);
        float beat = 1f - f.Percent(6) * (0.5f - 0.5f * Cos(Tools.Tau * f.T * 0.5f));
        _points = Points / (f.Percent(4) * beat);
        _height = f.Percent(5);
    }

    protected override float Point(int column, int row) =>
        column is < 0 or >= Points || row is < 0 or >= Points ? 0f : (_rows[row] >> (Points - 1 - column)) & 1;

    protected override LightColor ColorAt(float u, float v) =>
        Mix(_ground, _color, Sample(0.5f * Points + u * _points, 0.5f * Points + (_height - v) * _points));
}

internal sealed class RunningText : Stencil
{
    private readonly byte[] _columns;
    private readonly LightColor _color, _ground;
    private readonly float _points, _height, _start;

    public RunningText(FrameInfo f) : this(f, Font.ColumnsOf(f.Text), Font.Rows / f.Percent(3)) { }

    // The text comes in from the right and is gone on the left before it starts again.
    private RunningText(FrameInfo f, byte[] columns, float points) : this(f, columns, points, 2f * Tools.Pi * f.Map.BaseRadius * points) { }

    private RunningText(FrameInfo f, byte[] columns, float points, float room)
        : this(f, columns, points, room, FloorInt(f.T * 6f / (columns.Length + room))) { }

    // Round the tree the letters enter and leave at one place, where nobody can read them. For "all sides" that
    // place moves on by a quarter of a turn from one run to the next.
    private RunningText(FrameInfo f, byte[] columns, float points, float room, int run)
        : base(f, (Sides)f.Param[5] == Sides.AllSides ? Sides.Around : (Sides)f.Param[5], (Sides)f.Param[5] == Sides.AllSides ? 0.25f * (run & 3) : 0f)
    {
        _color = f.Color(1);
        _ground = f.Color(2);
        _points = points;
        _height = f.Percent(4);
        _columns = columns;
        _start = f.T * 6f - (columns.Length + room) * run - 0.5f * room;
    }

    protected override float Point(int column, int row) =>
        column < 0 || column >= _columns.Length || row is < 0 or >= Font.Rows ? 0f : (_columns[column] >> row) & 1;

    protected override LightColor ColorAt(float u, float v) =>
        Mix(_ground, _color, Sample(u * _points + _start, 0.5f * Font.Rows + (_height - v) * _points));
}

/// <summary>A film of the user's own.</summary>
internal sealed class OwnPicture : FlatScene
{
    private readonly Film? _film;
    private readonly LightColor _ground;
    private readonly float _points, _height;
    private readonly (int Now, int Next, float Share) _moment;

    public OwnPicture(FrameInfo f) : base(f, (Sides)f.Param[6], TurnedAt(f, f.Param[6]))
    {
        _film = f.Film;
        _ground = f.Color(2);
        _height = f.Percent(4);
        if (_film is null) return;
        _points = Math.Max(_film.Width, _film.Height) / f.Percent(3);    // points per height of the tree
        _moment = _film.At(f.T, f.Percent(5));
    }

    protected override LightColor ColorAt(float u, float v)
    {
        if (_film is null) return _ground;
        float column = 0.5f * _film.Width + u * _points, row = 0.5f * _film.Height + (_height - v) * _points;
        LightColor now = Sample(_moment.Now, column, row);
        return _moment.Share > 0f ? Mix(now, Sample(_moment.Next, column, row), _moment.Share) : now;
    }

    private LightColor Sample(int frame, float column, float row)
    {
        float c = column - 0.5f, r = row - 0.5f;
        int c0 = FloorInt(c), r0 = FloorInt(r);
        return Mix(Mix(Point(c0, r0), Point(c0 + 1, r0), c - c0), Mix(Point(c0, r0 + 1), Point(c0 + 1, r0 + 1), c - c0), r - r0);

        LightColor Point(int x, int y) => _film!.Point(frame, x, y, _ground);
    }
}

// ---------------------------------------------------------------- the test after a scan

/// <summary>A band of light rising from the lowest LED to the highest and then once round the tree.</summary>
public static class TestBand
{
    public const float Seconds = 10f;

    public static LightColor At(float t, LedMap map, in LedPosition p)
    {
        const float riseS = 5f;
        LightColor band = new(255, 190, 130), ground = new(0, 0, 14);
        if (!p.Known) return Black;
        t -= Seconds * FloorInt(t / Seconds);
        float light;
        if (t < riseS)
        {
            float half = map.Spacing > 0.04f ? 1.5f * map.Spacing : 0.06f;
            light = 1f - Abs(p.Height - (-half + (1f + 2f * half) * t / riseS)) / half;
        }
        else
        {
            float away = Abs(p.Turn - Wrap01((t - riseS) / (Seconds - riseS) + 0.5f));
            light = 1f - (away < 0.5f ? away : 1f - away) * (1f / 0.08f);
        }
        return Mix(ground, band, Smoothstep(light * 1.5f));
    }
}
