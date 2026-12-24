using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Luminance.Core.Effects;
using Luminance.Core.Mapping;

namespace Luminance.Core.Preview;

/// <summary>
/// Paints the glowing tree into a small picture. Light is added up as it does in reality and only then
/// brought to the brightness curve of a screen; so LEDs close to each other melt together, and the colours stay clean.
/// </summary>
public sealed class TreePainter
{
    private const int Steps = 4096, Rings = 512;
    private const float Brightest = 2.4f;     // more light than this looks the same
    private const float Hidden = 0.35f;       // share of the light that comes through the branches from behind
    private const float Reach = 4f;           // of the glow, in sizes of the LED

    private static readonly byte[] Curve = [.. Enumerable.Range(0, Steps).Select(i => (byte)MathF.Round(255f * MathF.Pow(Tone(i * Brightest / Steps), 1 / 2.2f)))];

    /// <summary>A bright middle and a wide faint halo, by the square of the distance.</summary>
    private static readonly float[] Shape = [.. Enumerable.Range(0, Rings + 1).Select(i =>
    {
        float d2 = i / (float)Rings, sizes2 = d2 * Reach * Reach, edge = 1f - d2;
        return (1.15f / (1f + 2.6f * sizes2 * (1f + 0.9f * sizes2)) + 0.05f * edge * edge) * edge * edge * edge;
    })];

    private float[] _light = [];
    private uint[] _pixels = [];
    private uint[] _ground = [];
    private (float Width, float Height, float Tilt, float Zoom, float Bottom, float Top) _groundOf;

    /// <summary>The colour of the page round the tree.</summary>
    public LightColor Background { get; init; } = new(13, 18, 22);

    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>Red, green, blue and full opacity in this order in memory, row by row from the top.</summary>
    public ReadOnlySpan<byte> Pixels => MemoryMarshal.AsBytes(_pixels.AsSpan(0, Width * Height));

    // Rises gently towards 1: bright spots do not end in a hard edge.
    private static float Tone(float light) => 1f - MathF.Exp(-1.3f * light);

    /// <param name="colors">One for each LED of the map, 0 to 255.</param>
    /// <param name="gain">Makes the light brighter than it is: a screen cannot glow as LEDs do.</param>
    public void Paint(LedMap map, TreeProjection view, ReadOnlySpan<LightColor> colors, float gain = 1f)
    {
        Begin(map, view);
        float dot = view.Dot;
        ReadOnlySpan<LedPosition> leds = map.Leds;
        for (int i = 0; i < leds.Length; ++i)
        {
            TreeProjection.Spot spot = view.Project(leds[i]);
            // On the far side of the tree, seen from here?
            float side = Math.Clamp((spot.Near - 1f) / (0.35f * Math.Max(map.BaseRadius, 0.05f)), -1f, 1f), through = Hidden + (1f - Hidden) * (0.5f + 0.5f * side);
            LightColor c = colors[i] * (gain * through / 255f);
            if (c.R + c.G + c.B > 0.004f) Glow(spot, dot * spot.Near, c);
            else Glow(spot, 0.45f * dot * spot.Near, new LightColor(0.035f, 0.045f, 0.05f) * through);    // a dark LED is still a little bead
        }
        Finish();
    }

    /// <summary>
    /// Paints where the LEDs hang instead of how they shine: a disc for each, and the string between them.
    /// </summary>
    /// <param name="colors">One for each LED of the map, 0 to 255.</param>
    /// <param name="chosen">Is marked with a ring.</param>
    public void PaintPlan(LedMap map, TreeProjection view, ReadOnlySpan<LightColor> colors, int? chosen = null)
    {
        Begin(map, view);
        _ground.CopyTo(_pixels, 0);
        var spots = new (TreeProjection.Spot Spot, int Led)[map.Count];
        for (int i = 0; i < spots.Length; ++i) spots[i] = (view.Project(map[i]), i);
        var line = new LightColor(120, 135, 145);
        for (int i = 1; i < spots.Length; ++i) Line(spots[i - 1].Spot, spots[i].Spot, line, 0.35f);

        Array.Sort(spots, (a, b) => a.Spot.Near.CompareTo(b.Spot.Near));
        float dot = Math.Clamp(0.8f * view.Dot, 0.006f * view.Width, 0.03f * view.Width);
        foreach ((TreeProjection.Spot spot, int led) in spots)
        {
            if (led == chosen) continue;
            float side = LightColor.Clamp01(0.5f + (spot.Near - 1f) / (0.7f * Math.Max(map.BaseRadius, 0.05f)));
            Disc(spot, dot * spot.Near, colors[led], 0.3f + 0.7f * side);
        }
        if (chosen is not { } one) return;
        TreeProjection.Spot place = view.Project(map[one]);
        float ring = 2.2f * dot;
        Disc(place, ring + 0.014f * view.Width, new LightColor(13, 18, 22), 0.9f);
        Disc(place, ring + 0.008f * view.Width, new LightColor(255, 255, 255), 1f);
        Disc(place, ring, new LightColor(13, 18, 22), 1f);
        Disc(place, 1.5f * dot, colors[one], 1f);
    }

    private void Disc(TreeProjection.Spot spot, float radius, LightColor color, float cover)
    {
        int fromX = Math.Max((int)(spot.X - radius - 1f), 0), toX = Math.Min((int)(spot.X + radius + 1f), Width - 1);
        int fromY = Math.Max((int)(spot.Y - radius - 1f), 0), toY = Math.Min((int)(spot.Y + radius + 1f), Height - 1);
        for (int y = fromY; y <= toY; ++y)
        {
            for (int x = fromX; x <= toX; ++x)
            {
                float away = MathF.Sqrt((x - spot.X) * (x - spot.X) + (y - spot.Y) * (y - spot.Y));
                Cover(x, y, color, cover * LightColor.Clamp01(radius + 0.5f - away));
            }
        }
    }

    private void Line(TreeProjection.Spot a, TreeProjection.Spot b, LightColor color, float cover)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        int steps = (int)MathF.Ceiling(MathF.Max(MathF.Abs(dx), MathF.Abs(dy)));
        if (steps > Width + Height) return;
        bool flat = MathF.Abs(dx) >= MathF.Abs(dy);
        for (int i = 0; i < steps; ++i)
        {
            float t = (i + 0.5f) / steps, x = a.X + t * dx, y = a.Y + t * dy;
            // Shared by the two pixels next to the line.
            float exact = flat ? y : x, whole = MathF.Floor(exact), part = exact - whole;
            (int X, int Y) one = flat ? ((int)x, (int)whole) : ((int)whole, (int)y), two = flat ? (one.X, one.Y + 1) : (one.X + 1, one.Y);
            Cover(one.X, one.Y, color, cover * (1f - part));
            Cover(two.X, two.Y, color, cover * part);
        }
    }

    private void Cover(int x, int y, LightColor color, float cover)
    {
        if (cover <= 0f || x < 0 || y < 0 || x >= Width || y >= Height) return;
        ref uint pixel = ref _pixels[y * Width + x];
        var mixed = LightColor.Mix(new LightColor(pixel & 255, pixel >> 8 & 255, pixel >> 16 & 255), color, cover);
        pixel = 0xFF000000 | (uint)mixed.B << 16 | (uint)mixed.G << 8 | (uint)mixed.R;
    }

    /// <summary>Starts with the bare tree in the size of the projection.</summary>
    private void Begin(LedMap map, TreeProjection view)
    {
        (Width, Height) = ((int)view.Width, (int)view.Height);
        if (_pixels.Length < Width * Height)
        {
            _pixels = new uint[Width * Height];
            _light = new float[4 * Width * Height];
        }
        (float, float, float, float, float, float) wanted = (view.Width, view.Height, view.Tilt, view.Scale, map.BaseRadius, map.TopRadius);
        if (_groundOf != wanted)
        {
            _ground = PaintGround(map, view);
            _groundOf = wanted;
        }
        Array.Clear(_light, 0, 4 * Width * Height);
    }

    private void Glow(TreeProjection.Spot spot, float dot, LightColor color)
    {
        float reach = MathF.Max(Reach * dot, 2f), reach2 = reach * reach, perReach = Rings / reach2;
        int fromY = Math.Max((int)MathF.Ceiling(spot.Y - reach), 0), toY = Math.Min((int)(spot.Y + reach), Height - 1);
        Vector128<float> light = Vector128.Create(color.R, color.G, color.B, 0f);
        for (int y = fromY; y <= toY; ++y)
        {
            float dy = y - spot.Y, dy2 = dy * dy, half = MathF.Sqrt(MathF.Max(reach2 - dy2, 0f));
            int fromX = Math.Max((int)MathF.Ceiling(spot.X - half), 0), toX = Math.Min((int)(spot.X + half), Width - 1);
            if (fromX > toX) continue;
            Span<Vector128<float>> row = MemoryMarshal.Cast<float, Vector128<float>>(_light.AsSpan(4 * (y * Width + fromX), 4 * (toX - fromX + 1)));
            float dx = fromX - spot.X;
            for (int x = 0; x < row.Length; ++x, ++dx) row[x] += light * Shape[Math.Min((int)((dx * dx + dy2) * perReach), Rings)];
        }
    }

    private void Finish()
    {
        const float scale = Steps / Brightest;
        for (int i = 0, n = Width * Height; i < n; ++i)
        {
            uint ground = _ground[i];
            float r = _light[4 * i], g = _light[4 * i + 1], b = _light[4 * i + 2];
            if (r + g + b <= 0f)
            {
                _pixels[i] = ground;
                continue;
            }
            // Much light of one colour burns out towards white.
            float over = Math.Max(Math.Max(r, Math.Max(g, b)) - 1f, 0f) * 0.25f;
            uint red = Curve[Math.Min((int)((r + over) * scale), Steps - 1)], green = Curve[Math.Min((int)((g + over) * scale), Steps - 1)],
                blue = Curve[Math.Min((int)((b + over) * scale), Steps - 1)];
            _pixels[i] = 0xFF000000 | Together(ground >> 16 & 255, blue) << 16 | Together(ground >> 8 & 255, green) << 8 | Together(ground & 255, red);
        }

        static uint Together(uint ground, uint light) => ground + light - ground * light / 255;
    }

    /// <summary>The dark tree itself: a cone with a hint of branches, before the background of the page.</summary>
    private uint[] PaintGround(LedMap map, TreeProjection view)
    {
        var ground = new uint[Width * Height];
        for (int y = 0; y < Height; ++y)
        {
            for (int x = 0; x < Width; ++x)
            {
                (float across, float up) = view.Unproject(x + 0.5f, y + 0.5f);
                // Six layers of branches; each is a little wider at its lower end. The tip is pointed.
                float layer = (up + 0.05f) * 5.5f, high = layer - MathF.Floor(layer);
                float half = (map.RadiusAt(up) + 0.03f) * (1.05f - 0.11f * high) * MathF.Sqrt(LightColor.Clamp01((1.08f - up) / 0.12f));
                float inside = Math.Min(half - MathF.Abs(across), Math.Min(up + 0.055f, 1.08f - up));
                float tree = LightColor.Smoothstep(0.5f + inside / 0.02f), round = LightColor.Clamp01(1f - MathF.Abs(across) / Math.Max(half, 0.01f));
                float shade = 0.5f + 0.5f * MathF.Sqrt(round) - 0.13f * high;
                float trunk = (1f - tree) * LightColor.Smoothstep(0.5f + Math.Min(0.022f - MathF.Abs(across), Math.Min(up + 0.095f, 0f - up)) / 0.012f);
                LightColor c = LightColor.Mix(LightColor.Mix(Background, new LightColor(40, 30, 22), trunk), new LightColor(8f + 15f * shade, 13f + 34f * shade, 16f + 25f * shade), tree);
                ground[y * Width + x] = 0xFF000000 | (uint)c.B << 16 | (uint)c.G << 8 | (uint)c.R;
            }
        }
        return ground;
    }
}
