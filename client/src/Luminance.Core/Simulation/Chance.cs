namespace Luminance.Core.Simulation;

/// <summary>Random numbers that are the same in every run for the same seed.</summary>
internal sealed class Chance(int seed)
{
    private readonly Random _random = new(seed);

    /// <summary>Between 0 and 1.</summary>
    public float Next() => _random.NextSingle();

    public float Next(float low, float high) => low + (high - low) * _random.NextSingle();

    public int Below(int count) => _random.Next(count);

    /// <summary>From the bell curve with a spread of 1.</summary>
    public float Normal()
    {
        double u = 1.0 - _random.NextDouble(), v = _random.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(Math.Tau * v));
    }

    /// <summary>
    /// Bell curve numbers of which neighbours are similar: a branch that is bent takes several LEDs with it.
    /// </summary>
    public float[] Wavy(int count)
    {
        float[] raw = [.. Enumerable.Range(0, count + 4).Select(_ => Normal())];
        const float norm = 4.3589f;    // square root of 1 + 4 + 9 + 4 + 1
        return [.. Enumerable.Range(0, count).Select(i => (raw[i] + 2 * raw[i + 1] + 3 * raw[i + 2] + 2 * raw[i + 3] + raw[i + 4]) / norm)];
    }

    /// <summary>A field of random numbers in which neighbours within about <paramref name="reach"/> pixels are similar.</summary>
    public float[] Clouds(int width, int height, float reach)
    {
        // Random numbers on a coarse grid, blended in between; the grid is finer than the reach.
        float cell = MathF.Max(1f, 1.8f * reach);
        int columns = (int)(width / cell) + 3, rows = (int)(height / cell) + 3;
        float[] grid = [.. Enumerable.Range(0, columns * rows).Select(_ => Normal())];
        var field = new float[width * height];
        for (int y = 0; y < height; ++y)
        {
            float v = y / cell;
            int y0 = (int)v;
            float ty = Smooth(v - y0);
            for (int x = 0; x < width; ++x)
            {
                float u = x / cell;
                int x0 = (int)u, i = y0 * columns + x0;
                float tx = Smooth(u - x0);
                float top = grid[i] + (grid[i + 1] - grid[i]) * tx;
                float bottom = grid[i + columns] + (grid[i + columns + 1] - grid[i + columns]) * tx;
                field[y * width + x] = 1.35f * (top + (bottom - top) * ty);    // blending makes the spread smaller
            }
        }
        return field;

        static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
