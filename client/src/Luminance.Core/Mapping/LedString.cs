using System.Numerics;

namespace Luminance.Core.Mapping;

/// <summary>
/// The LEDs in the order of the wire. The wire between two of them has a fixed length, and this knowledge
/// completes a map: it uncovers LEDs that cannot hang where they were seen (usually a reflection), decides how
/// deep in the tree an LED hangs that was seen from one side only, and gives a place to those
/// nobody has seen.
/// </summary>
internal sealed class LedString
{
    private const int Reach = 6;             // farther neighbours say nothing about an LED
    private const int LongestGap = 8;        // LEDs in a row that can be placed with some confidence
    private const float Slack = 1.25f;       // allowance on the length of the wire

    private readonly Vector3?[] _places;
    private readonly int[] _sides;           // from how many sides each LED was seen
    private readonly IReadOnlyList<Ray>[] _rays;
    private readonly Cone _cone;
    private readonly float _wire;            // the longest distance between two neighbours

    /// <param name="measured">Positions of the LEDs seen from two sides or more, null for the others.</param>
    /// <param name="sides">From how many sides each LED was seen.</param>
    /// <param name="rays">The lines of sight to each LED.</param>
    /// <param name="cone">The cone the string is wound round.</param>
    public LedString(Vector3?[] measured, int[] sides, IReadOnlyList<Ray>[] rays, Cone cone)
    {
        _places = [.. measured];
        _sides = [.. sides];
        _rays = rays;
        _cone = cone;
        if (_places.Count(p => p is not null) >= 12)
        {
            _wire = WireLength(_places, Vector3.Distance);
            Drop(Vector3.Distance);
            PlaceSingles();
            Drop(Vector3.Distance);
        }
        else
        {
            // One view: every LED is put on the side of the cone that the camera sees. How deep
            // it hangs is a guess, so neighbours can only be compared across the line of sight.
            for (int i = 0; i < _places.Length; ++i)
            {
                if (_rays[i].Count > 0) _places[i] = _rays[i][0].At(_cone.Meet(_rays[i][0]).In);
            }
            Vector3 way = Vector3.Normalize(_rays.Where(r => r.Count > 0).Aggregate(Vector3.Zero, (sum, r) => sum + Vector3.Normalize(r[0].Way)));
            float Across(Vector3 a, Vector3 b) => Vector3.Cross(a - b, way).Length();
            _wire = WireLength(_places, Across);
            Drop(Across);
        }
    }

    /// <summary>The finished map, with the height from the lowest to the highest LED as its unit.</summary>
    public LedMap ToMap(MapView view, uint id)
    {
        int leds = _places.Length;
        (float lowest, float highest) = Limits();
        float scale = 1f / MathF.Max(highest - lowest, 1e-3f);
        for (int i = 0; i < leds; ++i)
        {
            if (_places[i] is { } p) _places[i] = new Vector3(p.X * scale, Math.Clamp((p.Y - lowest) * scale, 0f, 1f), p.Z * scale);
        }
        float bottom = MathF.Max(_cone.RadiusAt(lowest) * scale, 0.05f), top = MathF.Max(_cone.RadiusAt(highest) * scale, 0.01f);

        var map = new LedPosition[leds];
        for (int i = 0; i < leds; ++i)
        {
            if (_places[i] is not { } p) continue;
            byte quality = (byte)(_sides[i] >= 3 ? 100 : _sides[i] == 2 ? 90 : 60);
            map[i] = new LedPosition(i, p.X, p.Y, p.Z, _sides[i] > 1 ? LedFlags.None : LedFlags.DepthGuessed, quality);
        }
        FillGaps(map, _wire * scale, bottom, top);
        return new LedMap(map, bottom, top, Spacing(map), view, id);
    }

    /// <summary>The longest distance between two LEDs next to each other, without the odd wrong one.</summary>
    private static float WireLength(Vector3?[] places, Func<Vector3, Vector3, float> distance)
    {
        var steps = new List<float>();
        for (int i = 1; i < places.Length; ++i)
        {
            if (places[i - 1] is { } a && places[i] is { } b) steps.Add(distance(a, b));
        }
        if (steps.Count < 5) return 0.08f;
        steps.Sort();
        return MathF.Max(MathF.Min(steps[(int)(0.9f * (steps.Count - 1))], 2f * steps[steps.Count / 2]), 0.005f);
    }

    /// <summary>LEDs with a known place not farther than <see cref="Reach"/> numbers away.</summary>
    private IEnumerable<int> Neighbours(int led)
    {
        for (int i = Math.Max(led - Reach, 0); i <= Math.Min(led + Reach, _places.Length - 1); ++i)
        {
            if (i != led && _places[i] is not null) yield return i;
        }
    }

    /// <summary>
    /// Forgets the LEDs that most of their neighbours contradict. The worst go first: next to a
    /// wrong one right ones look suspicious as well.
    /// </summary>
    private void Drop(Func<Vector3, Vector3, float> distance)
    {
        foreach (float most in new[] { 0.75f, 0.5f, 0.5f })
        {
            var doubtful = new List<int>();
            for (int i = 0; i < _places.Length; ++i)
            {
                if (_places[i] is not { } p) continue;
                int near = 0, far = 0;
                foreach (int j in Neighbours(i))
                {
                    ++near;
                    if (distance(p, _places[j]!.Value) > Slack * _wire * Math.Abs(i - j)) ++far;
                }
                if (near > 0 && far > most * near) doubtful.Add(i);
            }
            foreach (int i in doubtful) _places[i] = null;
        }
    }

    /// <summary>
    /// Puts LEDs that were not measured on one of their lines of sight, as deep as the cone and
    /// the neighbours on the wire suggest.
    /// </summary>
    private void PlaceSingles()
    {
        int[] open = [.. Enumerable.Range(0, _places.Length).Where(i => _places[i] is null && _rays[i].Count > 0)];
        for (int round = 0; round < 2; ++round)
        {
            foreach (int i in open)
            {
                Vector3? best = null;
                float least = float.MaxValue;
                foreach (Ray ray in _rays[i])
                {
                    (float start, float end) = _cone.Meet(ray);
                    float length = ray.Way.Length(), margin = 0.12f / length;
                    for (float t = start - margin; t <= end + margin; t += 0.01f / length)
                    {
                        Vector3 p = ray.At(t);
                        float misfit = Misfit(i, p) + (end > start ? 2f * Math.Clamp((t - start) / (end - start), 0f, 1f) : 0f);
                        if (misfit >= least) continue;
                        least = misfit;
                        best = p;
                    }
                }
                _places[i] = best;
                _sides[i] = 1;
            }
        }
    }

    /// <summary>How little a place suits the tree and the neighbours on the wire.</summary>
    private float Misfit(int led, Vector3 p)
    {
        float off = MathF.Sqrt(p.X * p.X + p.Z * p.Z) - _cone.RadiusAt(p.Y);
        off /= off > 0f ? 0.04f : 0.08f;    // LEDs hang inside the tree rather than in the air
        float sum = off * off;
        foreach (int j in Neighbours(led))
        {
            int gap = Math.Abs(led - j);
            float excess = (Vector3.Distance(p, _places[j]!.Value) - _wire * gap) / (0.3f * _wire * MathF.Sqrt(gap));
            if (excess > 0f) sum += MathF.Min(excess * excess, 16f) * (_sides[j] > 1 ? 1f : 0.3f);
        }
        return sum;
    }

    /// <summary>
    /// Heights of the lowest and the highest LED. Everything else is measured in between, so one
    /// reflection below the tree would bend the whole map. An LED seen from one side only counts
    /// if its neighbours confirm it.
    /// </summary>
    private (float Lowest, float Highest) Limits()
    {
        var heights = new List<float>();
        for (int i = 0; i < _places.Length; ++i)
        {
            if (_places[i] is not { } p) continue;
            if (_sides[i] > 1 || (HeightAmongNeighbours(i) is { } y && MathF.Abs(p.Y - y) < 0.6f * _wire)) heights.Add(p.Y);
        }
        if (heights.Count < 6) heights = [.. _places.Where(p => p is not null).Select(p => p!.Value.Y)];
        return (heights.Min(), heights.Max());
    }

    /// <summary>The height of an LED according to the straight line through its neighbours; null if there are too few.</summary>
    private float? HeightAmongNeighbours(int led)
    {
        float n = 0f, sx = 0f, sy = 0f, sxx = 0f, sxy = 0f;
        foreach (int j in Neighbours(led))
        {
            float x = j - led, y = _places[j]!.Value.Y;
            n += 1f;
            sx += x;
            sy += y;
            sxx += x * x;
            sxy += x * y;
        }
        float d = n * sxx - sx * sx;
        return n >= 3f && d > 0f ? (sxx * sy - sx * sxy) / d : null;
    }

    private void FillGaps(LedPosition[] map, float wire, float bottom, float top)
    {
        int leds = _places.Length;
        int[] known = [.. Enumerable.Range(0, leds).Where(i => _places[i] is not null)];
        // Which way round the string climbs: the sum of the short ways between neighbours.
        float sense = 0f;
        for (int j = 1; j < known.Length; ++j)
        {
            if (known[j] - known[j - 1] <= 3) sense += ShortWay(At(known[j - 1]), At(known[j]));
        }

        for (int j = 1; j < known.Length; ++j)
        {
            int a = known[j - 1], b = known[j], gap = b - a;
            if (gap < 2) continue;
            Vector3 from = At(a), to = At(b);
            float around = Around(from, to, gap * wire, MathF.Sign(sense));
            for (int i = a + 1; i < b; ++i)
            {
                float share = (i - a) / (float)gap;
                Put(i, MathF.Atan2(from.X, from.Z) + around * share, from.Y + (to.Y - from.Y) * share,
                    RadiusOf(from) + (RadiusOf(to) - RadiusOf(from)) * share, Math.Min(i - a, b - i));
            }
        }

        // Before the first and behind the last LED that was seen the string goes on as it does there.
        Extend(known[0], -1);
        Extend(known[^1], leds);

        Vector3 At(int led) => _places[led]!.Value;

        void Extend(int last, int end)
        {
            if (last == end) return;
            int direction = Math.Sign(end - last);
            float angle = MathF.Atan2(At(last).X, At(last).Z), y = At(last).Y;
            float climb = known.Length > 1 ? (At(known[^1]).Y - At(known[0]).Y) / (known[^1] - known[0]) : 0f;
            for (int i = last + direction; i != end; i += direction)
            {
                y = Math.Clamp(y + direction * climb, 0f, 1f);
                float radius = bottom + (top - bottom) * y;
                angle += direction * MathF.Sign(sense) * 0.8f * wire / MathF.Max(radius, 0.05f);
                Put(i, angle, y, radius, Math.Abs(i - last));
            }
        }

        void Put(int i, float angle, float y, float radius, int fromKnown)
        {
            LedFlags flags = LedFlags.Interpolated | (fromKnown > LongestGap / 2 ? LedFlags.Unknown : LedFlags.None);
            map[i] = new LedPosition(i, radius * MathF.Sin(angle), y, radius * MathF.Cos(angle), flags, (byte)Math.Max(5, 45 - 5 * fromKnown));
        }
    }

    /// <summary>
    /// The angle the string goes round the trunk between two LEDs. The missing ones were not seen,
    /// so they often hang on the far side: the way whose length suits the wire is taken.
    /// </summary>
    private static float Around(Vector3 from, Vector3 to, float wire, float sense)
    {
        float direct = ShortWay(from, to), radius = 0.5f * (RadiusOf(from) + RadiusOf(to)), rise = to.Y - from.Y;
        float best = direct, least = float.MaxValue;
        for (int turns = -2; turns <= 2; ++turns)
        {
            float way = direct + turns * MathF.Tau, length = MathF.Sqrt(way * way * radius * radius + rise * rise);
            // A wire hangs a little loose, and a string that climbs to the right does not suddenly turn round.
            float misfit = MathF.Abs(length - 0.85f * wire) + (way * sense < 0f && MathF.Abs(way) > 1f ? 0.5f * wire : 0f);
            if (misfit >= least) continue;
            least = misfit;
            best = way;
        }
        return best;
    }

    private static float RadiusOf(Vector3 p) => MathF.Sqrt(p.X * p.X + p.Z * p.Z);

    private static float ShortWay(Vector3 from, Vector3 to) =>
        MathF.IEEERemainder(MathF.Atan2(to.X, to.Z) - MathF.Atan2(from.X, from.Z), MathF.Tau);

    /// <summary>Middle value of the distance from each LED to its nearest one.</summary>
    private static float Spacing(LedPosition[] map)
    {
        if (map.Length < 2) return 0.05f;
        var nearest = new float[map.Length];
        for (int i = 0; i < map.Length; ++i)
        {
            float least = float.MaxValue;
            for (int j = 0; j < map.Length; ++j)
            {
                if (i == j) continue;
                float dx = map[i].X - map[j].X, dy = map[i].Y - map[j].Y, dz = map[i].Z - map[j].Z;
                least = MathF.Min(least, dx * dx + dy * dy + dz * dz);
            }
            nearest[i] = MathF.Sqrt(least);
        }
        Array.Sort(nearest);
        return Math.Clamp(nearest[nearest.Length / 2], 0.005f, 0.3f);
    }
}
