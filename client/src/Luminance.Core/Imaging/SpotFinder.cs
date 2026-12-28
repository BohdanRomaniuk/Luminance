namespace Luminance.Core.Imaging;

/// <summary>Finds the spots of light in a picture of brightness.</summary>
internal static class SpotFinder
{
    private const int Border = 6;       // closer to the edge a spot is not complete
    private const float Faintest = 0.003f;

    /// <summary>
    /// Local maxima that stand out from the noise by six times its strength.
    /// </summary>
    /// <param name="light">Brightness without the light of the room.</param>
    /// <param name="room">The light of the room: noise grows with it.</param>
    public static List<Spot> Find(float[] light, float[] room, int width, int height)
    {
        float[] smooth = Blur(light, width, height), noise = BoxBlur(room, width, height, 2);
        return Find(smooth, noise, width, height, Border);
    }

    private static List<Spot> Find(float[] smooth, float[] room, int width, int height, int border)
    {
        // Every fifth pixel in both directions is enough to know the noise.
        var sample = new float[((width + 4) / 5) * ((height + 4) / 5)];
        float typical = Median(Sampled(i => room[i])) + 0.02f;
        float NoiseAt(int i) => MathF.Sqrt((room[i] + 0.02f) / typical);

        // The middle value and the usual distance from it: the few pixels with LEDs do not count.
        float middle = Median(Sampled(i => smooth[i] / NoiseAt(i)));
        for (int i = 0; i < sample.Length; ++i) sample[i] = MathF.Abs(sample[i] - middle);
        float deviation = 1.4826f * Median(sample);

        Span<float> Sampled(Func<int, float> value)
        {
            int n = 0;
            for (int y = 0; y < height; y += 5)
            {
                for (int x = 0; x < width; x += 5) sample[n++] = value(y * width + x);
            }
            return sample;
        }

        var rows = new List<Spot>[height];
        Parallel.For(border, Math.Max(border, height - border), y =>
        {
            for (int x = border; x < width - border; ++x)
            {
                int i = y * width + x;
                if (smooth[i] <= middle + Faintest || smooth[i] <= middle + 6f * deviation * NoiseAt(i) || !IsHighest(smooth, i, width)) continue;
                (rows[y] ??= []).Add(Centre(smooth, x, y, width));
            }
        });
        return [.. rows.Where(r => r is not null).SelectMany(r => r)];
    }

    /// <summary>
    /// The brightest spots of a single frame, for finding out how the phone has moved. Half the
    /// size is enough for that. The light of the room is not known here; what is brighter than its
    /// surroundings counts.
    /// </summary>
    public static List<Spot> FindInFrame(Photo photo, int most = 250)
    {
        int width = photo.Width / 2, height = photo.Height / 2;
        var light = new float[width * height];
        Parallel.For(0, height, y =>
        {
            float[] linear = Photo.Linear;
            for (int row = 0; row < 2; ++row)
            {
                ReadOnlySpan<byte> rgb = photo.Rgb.AsSpan(3 * (2 * y + row) * photo.Width, 6 * width);
                Span<float> to = light.AsSpan(y * width, width);
                for (int x = 0; x < to.Length; ++x)
                {
                    int i = 6 * x;
                    to[x] += linear[rgb[i]] + linear[rgb[i + 1]] + linear[rgb[i + 2]] + linear[rgb[i + 3]] + linear[rgb[i + 4]] + linear[rgb[i + 5]];
                }
            }
        });
        for (int i = 0; i < light.Length; ++i) light[i] *= 0.25f;
        float[] surroundings = BoxBlur(light, width, height, 8), smooth = Blur(light, width, height);
        for (int i = 0; i < light.Length; ++i) smooth[i] -= surroundings[i];
        List<Spot> spots = Find(smooth, surroundings, width, height, 5);
        spots.Sort((a, b) => b.Brightness.CompareTo(a.Brightness));
        if (spots.Count > most) spots.RemoveRange(most, spots.Count - most);
        for (int i = 0; i < spots.Count; ++i) spots[i] = new Spot(2 * spots[i].X + 0.5f, 2 * spots[i].Y + 0.5f, spots[i].Brightness);
        return spots;
    }

    // The neighbours within about 3 pixels. Of two equal ones the first wins, so that a flat top
    // gives one spot.
    private static bool IsHighest(float[] v, int at, int width)
    {
        float here = v[at];
        for (int dy = -3; dy <= 3; ++dy)
        {
            int reach = Math.Abs(dy) == 3 ? 0 : Math.Abs(dy) == 2 ? 2 : 3;
            for (int dx = -reach; dx <= reach; ++dx)
            {
                int other = at + dy * width + dx;
                if (v[other] > here || (v[other] == here && other < at)) return false;
            }
        }
        return true;
    }

    // Centre of gravity of what lies above half the height of the spot.
    private static Spot Centre(float[] v, int cx, int cy, int width)
    {
        float peak = v[cy * width + cx], half = 0.5f * peak, sum = 0, x = 0, y = 0;
        for (int dy = -4; dy <= 4; ++dy)
        {
            for (int dx = -4; dx <= 4; ++dx)
            {
                if (dx * dx + dy * dy > 16) continue;
                float w = v[(cy + dy) * width + cx + dx] - half;
                if (w <= 0) continue;
                sum += w;
                x += w * dx;
                y += w * dy;
            }
        }
        return new Spot(cx + x / sum, cy + y / sum, peak);
    }

    private static readonly float[] Kernel = MakeKernel(1.2f, 5);

    private static float[] MakeKernel(float sigma, int radius)
    {
        float[] k = [.. Enumerable.Range(-radius, 2 * radius + 1).Select(i => MathF.Exp(-i * i / (2 * sigma * sigma)))];
        float sum = k.Sum();
        return [.. k.Select(v => v / sum)];
    }

    // Takes the noise of single pixels away without making the spots much wider.
    private static float[] Blur(float[] v, int width, int height)
    {
        int r = Kernel.Length / 2;
        var across = new float[v.Length];
        var result = new float[v.Length];
        Parallel.For(0, height, y =>
        {
            int row = y * width;
            for (int x = 0; x < width; ++x)
            {
                float sum = 0;
                if (x >= r && x < width - r)
                {
                    for (int k = -r; k <= r; ++k) sum += Kernel[k + r] * v[row + x + k];
                }
                else
                {
                    for (int k = -r; k <= r; ++k) sum += Kernel[k + r] * v[row + Math.Clamp(x + k, 0, width - 1)];
                }
                across[row + x] = sum;
            }
        });
        Parallel.For(0, height, y =>
        {
            Span<float> to = result.AsSpan(y * width, width);
            for (int k = -r; k <= r; ++k)
            {
                ReadOnlySpan<float> from = across.AsSpan(Math.Clamp(y + k, 0, height - 1) * width, width);
                float weight = Kernel[k + r];
                for (int x = 0; x < to.Length; ++x) to[x] += weight * from[x];
            }
        });
        return result;
    }

    /// <summary>Mean of a square of (2 r + 1)² pixels round each pixel.</summary>
    private static float[] BoxBlur(float[] v, int width, int height, int r)
    {
        var across = new float[v.Length];
        var result = new float[v.Length];
        Parallel.For(0, height, y =>
        {
            int row = y * width;
            float sum = 0;
            for (int k = -r; k <= r; ++k) sum += v[row + Math.Clamp(k, 0, width - 1)];
            for (int x = 0; x < width; ++x)
            {
                across[row + x] = sum / (2 * r + 1);
                sum += v[row + Math.Min(x + r + 1, width - 1)] - v[row + Math.Max(x - r, 0)];
            }
        });
        const int strip = 64;
        Parallel.For(0, (width + strip - 1) / strip, s =>
        {
            for (int x = s * strip, end = Math.Min(x + strip, width); x < end; ++x)
            {
                float sum = 0;
                for (int k = -r; k <= r; ++k) sum += across[Math.Clamp(k, 0, height - 1) * width + x];
                for (int y = 0; y < height; ++y)
                {
                    result[y * width + x] = sum / (2 * r + 1);
                    sum += across[Math.Min(y + r + 1, height - 1) * width + x] - across[Math.Max(y - r, 0) * width + x];
                }
            }
        });
        return result;
    }

    /// <summary>The middle value. Changes the order of the numbers.</summary>
    private static float Median(Span<float> values)
    {
        // Divides the numbers again and again and goes on with the part that holds the middle.
        int wanted = values.Length / 2, low = 0, high = values.Length - 1;
        while (low < high)
        {
            float pivot = values[(low + high) / 2];
            int i = low, j = high;
            while (i <= j)
            {
                while (values[i] < pivot) ++i;
                while (values[j] > pivot) --j;
                if (i > j) break;
                (values[i], values[j]) = (values[j], values[i]);
                ++i;
                --j;
            }
            if (wanted <= j) high = j;
            else if (wanted >= i) low = i;
            else break;
        }
        return values.Length == 0 ? 0f : values[wanted];
    }
}
