namespace Luminance.Core.Imaging;

/// <summary>
/// How the picture has moved between two frames of a phone held by hand: shifted, turned and a
/// little larger or smaller. Leads from a place in the reference frame to the same place in another.
/// </summary>
public readonly record struct Movement(float A, float B, float X, float Y)
{
    public static readonly Movement None = new(1, 0, 0, 0);

    public (float X, float Y) Apply(float x, float y) => (A * x - B * y + X, B * x + A * y + Y);

    /// <summary>The largest shift anywhere in a picture of this size, in pixels.</summary>
    public float Largest(int width, int height)
    {
        float largest = 0;
        foreach ((float x, float y) in new[] { (0f, 0f), (width, 0f), (0f, height), (width, (float)height) })
        {
            (float u, float v) = Apply(x, y);
            largest = MathF.Max(largest, MathF.Sqrt((u - x) * (u - x) + (v - y) * (v - y)));
        }
        return largest;
    }

    /// <summary>
    /// Finds the movement from the spots of light in both frames. They are the same LEDs, only in
    /// other colours.
    /// </summary>
    /// <param name="reach">The farthest a spot may have moved, in pixels.</param>
    /// <returns>Null if the spots of the two frames do not fit together.</returns>
    internal static Movement? Between(IReadOnlyList<Spot> reference, IReadOnlyList<Spot> other, int reach = 60)
    {
        if (reference.Count < 6 || other.Count < 6) return null;

        // Every pair of spots votes for the shift between them. Pairs of the same LED agree, all
        // others are spread over the whole field.
        const int cell = 3;
        int cells = 2 * reach / cell + 1;
        var votes = new int[cells * cells];
        foreach (Spot r in reference)
        {
            foreach (Spot o in other)
            {
                int dx = (int)MathF.Round((o.X - r.X) / cell) + cells / 2, dy = (int)MathF.Round((o.Y - r.Y) / cell) + cells / 2;
                if (dx > 0 && dx < cells - 1 && dy > 0 && dy < cells - 1) ++votes[dy * cells + dx];
            }
        }
        int best = 0, most = -1;
        for (int y = 1; y < cells - 1; ++y)
        {
            for (int x = 1; x < cells - 1; ++x)
            {
                int sum = 0;
                for (int j = -1; j <= 1; ++j)
                {
                    for (int i = -1; i <= 1; ++i) sum += votes[(y + j) * cells + x + i];
                }
                if (sum > most)
                {
                    most = sum;
                    best = y * cells + x;
                }
            }
        }

        var movement = new Movement(1, 0, (best % cells - cells / 2) * cell, (best / cells - cells / 2) * cell);
        int matched = 0;
        foreach (float near in new[] { 7f, 4f, 2.5f, 2f })
        {
            (Movement? better, matched) = Refine(movement, reference, other, near);
            if (better is null) return null;
            movement = better.Value;
        }
        return matched >= Math.Max(6, Math.Min(reference.Count, other.Count) / 4) ? movement : null;
    }

    // Least squares over the pairs that lie closer together than `near`.
    private static (Movement?, int) Refine(Movement now, IReadOnlyList<Spot> reference, IReadOnlyList<Spot> other, float near)
    {
        double n = 0, sx = 0, sy = 0, su = 0, sv = 0, sxx = 0, sxu = 0, sxv = 0;
        var pairs = new List<(float X, float Y, float U, float V)>();
        foreach (Spot r in reference)
        {
            (float x, float y) = now.Apply(r.X, r.Y);
            float closest = near * near;
            Spot? partner = null;
            foreach (Spot o in other)
            {
                float d = (o.X - x) * (o.X - x) + (o.Y - y) * (o.Y - y);
                if (d >= closest) continue;
                closest = d;
                partner = o;
            }
            if (partner is not { } p) continue;
            pairs.Add((r.X, r.Y, p.X, p.Y));
            n += 1;
            sx += r.X;
            sy += r.Y;
            su += p.X;
            sv += p.Y;
        }
        if (n < 6) return (null, 0);
        sx /= n;
        sy /= n;
        su /= n;
        sv /= n;
        foreach ((float x, float y, float u, float v) in pairs)
        {
            double px = x - sx, py = y - sy, pu = u - su, pv = v - sv;
            sxx += px * px + py * py;
            sxu += px * pu + py * pv;
            sxv += px * pv - py * pu;
        }
        if (sxx <= 0) return (null, 0);
        double a = sxu / sxx, b = sxv / sxx;
        return (new Movement((float)a, (float)b, (float)(su - a * sx + b * sy), (float)(sv - b * sx - a * sy)), (int)n);
    }
}
