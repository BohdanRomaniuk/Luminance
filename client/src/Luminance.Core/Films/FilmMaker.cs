using Luminance.Core.Imaging;

namespace Luminance.Core.Films;

/// <summary>
/// Makes a film out of a picture or an animation from outside. What the tree can show is coarse: about ten LEDs lie
/// side by side in a picture. So the subject is cut out and made as large as possible, and the few points that remain
/// are averages of light, made brighter and stronger in colour.
/// </summary>
public static class FilmMaker
{
    /// <summary>Points along the longer side. More would only add detail that falls between the LEDs.</summary>
    public const int UsualSide = 16;

    private const int WorkingPoints = 6;              // pixels per point and direction that are kept at first
    private const float Even = 0.10f, VeryEven = 0.03f;    // how much the colours of an even background may differ
    private const float LeastOfBorder = 0.6f;         // the rest may belong to a subject that touches the border
    private const float Mixed = 0.40f;                // pixels at the edge of the subject are partly background
    private const float MostGain = 6f, Strength = 1.35f;

    /// <param name="cutOut">Leave out an even background, so that only the subject is shown on the ground of the effect.</param>
    /// <exception cref="InvalidDataException">There is no picture.</exception>
    public static Film Make(IEnumerable<ArtworkFrame> pictures, int side = UsualSide, bool cutOut = true)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(side is >= 4 and <= Film.MaxSide, true, nameof(side));
        int most = Math.Min(Film.MaxFrames, (Film.MaxFileSize - Film.SizeOf(0, 0, Film.MaxColors, 0)) / (2 + side * side));
        List<(Patch Patch, int Milliseconds)> frames = Collect(pictures, side * WorkingPoints, most);
        if (frames.Count == 0) throw new InvalidDataException("There is no picture.");

        Patch first = frames[0].Patch;
        bool shaped = first.Pixels.Count(p => p.Opacity < 0.5f) > first.Pixels.Length / 50;
        if (!shaped && cutOut && EvenBorder(first) is { } background)
        {
            foreach ((Patch patch, _) in frames) CutOut(patch, background.Color, background.Tolerance);
            shaped = true;
        }
        Box box = shaped ? Content(frames.Select(f => f.Patch)) : new Box(0, 0, first.Width, first.Height).Square();
        if (box.Width <= 0) throw new InvalidDataException("The picture is empty.");

        // The longer side gets all the points, and the points are square.
        float cell = Math.Max(box.Width, box.Height) / side;
        int columns = Math.Clamp((int)MathF.Ceiling(box.Width / cell - 0.25f), 1, side), rows = Math.Clamp((int)MathF.Ceiling(box.Height / cell - 0.25f), 1, side);
        float left = box.X + 0.5f * (box.Width - columns * cell), top = box.Y + 0.5f * (box.Height - rows * cell);
        Light[][] points = [.. frames.Select(f => Average(f.Patch, left, top, cell, columns, rows))];
        Brighten(points);

        (int[] colors, byte[][] numbers) = ColorReducer.Reduce([.. points.Select(frame => frame.Select(p => p.Opacity > 0f ? p.ToHex() : -1).ToArray())], Film.MaxColors);
        var film = new List<FilmFrame>();
        for (int i = 0; i < frames.Count; ++i)
        {
            int milliseconds = Math.Clamp(frames[i].Milliseconds, Film.MinMilliseconds, Film.MaxMilliseconds);
            if (film.Count > 0 && film[^1].Points.AsSpan().SequenceEqual(numbers[i]) && film[^1].Milliseconds + milliseconds <= Film.MaxMilliseconds)
                film[^1] = film[^1] with { Milliseconds = film[^1].Milliseconds + milliseconds };
            else
                film.Add(new FilmFrame(milliseconds, numbers[i]));
        }
        return new Film(columns, rows, colors, film);
    }

    /// <summary>One picture that does not move.</summary>
    public static Film Make(Artwork picture, int side = UsualSide, bool cutOut = true) => Make([new ArtworkFrame(picture, 1000)], side, cutOut);

    /// <summary>
    /// Makes the pictures small at once: an animation is far too large to be kept as it is. If there are too many of
    /// them, every second one is left out, again and again.
    /// </summary>
    private static List<(Patch Patch, int Milliseconds)> Collect(IEnumerable<ArtworkFrame> pictures, int side, int most)
    {
        var frames = new List<(Patch Patch, int Milliseconds)>();
        int step = 1, number = 0;
        foreach (ArtworkFrame picture in pictures)
        {
            if (number++ % step != 0)
            {
                frames[^1] = (frames[^1].Patch, frames[^1].Milliseconds + picture.Milliseconds);
                continue;
            }
            if (frames.Count == most)
            {
                for (int i = 0; 2 * i < frames.Count; ++i)
                {
                    int next = 2 * i + 1 < frames.Count ? frames[2 * i + 1].Milliseconds : 0;
                    frames[i] = (frames[2 * i].Patch, frames[2 * i].Milliseconds + next);
                }
                frames.RemoveRange((frames.Count + 1) / 2, frames.Count / 2);
                step *= 2;
                if ((number - 1) % step != 0)
                {
                    frames[^1] = (frames[^1].Patch, frames[^1].Milliseconds + picture.Milliseconds);
                    continue;
                }
            }
            frames.Add((Patch.Of(picture.Picture, side), picture.Milliseconds));
        }
        return frames;
    }

    /// <summary>
    /// The colour of the background, if most of the border has the same one. The more even it is, the less may other
    /// places differ from it to count as background: a white beard on white paper is only told apart by its faint edge.
    /// </summary>
    private static (Light Color, float Tolerance)? EvenBorder(Patch patch)
    {
        List<Light> border = [];
        for (int x = 0; x < patch.Width; ++x) border.AddRange([patch[x, 0], patch[x, patch.Height - 1]]);
        for (int y = 1; y < patch.Height - 1; ++y) border.AddRange([patch[0, y], patch[patch.Width - 1, y]]);
        Light middle = Middle(border);
        List<Light> even = border.FindAll(p => p.Difference(middle) < Even);
        if (even.Count < LeastOfBorder * border.Count) return null;
        middle = Middle(even);
        float[] differences = [.. even.Select(p => p.Difference(middle)).Order()];
        return (middle, Math.Clamp(3f * differences[(int)(0.85f * (differences.Length - 1))], VeryEven, Even));

        static Light Middle(List<Light> pixels) => new(Median(pixels.Select(p => p.R)), Median(pixels.Select(p => p.G)), Median(pixels.Select(p => p.B)), 1f);

        static float Median(IEnumerable<float> values)
        {
            float[] sorted = [.. values.Order()];
            return sorted[sorted.Length / 2];
        }
    }

    /// <summary>Takes away what has the colour of the background and is connected with the border.</summary>
    private static void CutOut(Patch patch, Light background, float tolerance)
    {
        var open = new Stack<(int X, int Y)>();
        var edge = new List<(int X, int Y)>();
        for (int x = 0; x < patch.Width; ++x) { Try(x, 0); Try(x, patch.Height - 1); }
        for (int y = 0; y < patch.Height; ++y) { Try(0, y); Try(patch.Width - 1, y); }
        while (open.TryPop(out (int X, int Y) p))
        {
            Try(p.X - 1, p.Y);
            Try(p.X + 1, p.Y);
            Try(p.X, p.Y - 1);
            Try(p.X, p.Y + 1);
        }
        foreach ((int x, int y) in edge) patch[x, y] = default;

        void Try(int x, int y)
        {
            if (x < 0 || y < 0 || x >= patch.Width || y >= patch.Height || patch[x, y].Opacity == 0f) return;
            float difference = patch[x, y].Difference(background);
            if (difference < tolerance)
            {
                patch[x, y] = default;
                open.Push((x, y));
            }
            else if (difference < Mixed)
            {
                edge.Add((x, y));
            }
        }
    }

    /// <summary>The part that is not empty in at least one of the pictures.</summary>
    private static Box Content(IEnumerable<Patch> patches)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        foreach (Patch patch in patches)
        {
            for (int y = 0; y < patch.Height; ++y)
            {
                for (int x = 0; x < patch.Width; ++x)
                {
                    if (patch[x, y].Opacity < 0.5f) continue;
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
            }
        }
        return right < 0 ? default : new Box(left, top, right + 1 - left, bottom + 1 - top);
    }

    private static Light[] Average(Patch patch, float left, float top, float cell, int columns, int rows)
    {
        const int samples = 8;    // per point and direction
        var sums = new Light[columns * rows];
        for (int i = 0; i < sums.Length; ++i)
        {
            Light sum = default;
            for (int s = 0; s < samples * samples; ++s)
            {
                float x = left + (i % columns + (s % samples + 0.5f) / samples) * cell, y = top + (i / columns + (s / samples + 0.5f) / samples) * cell;
                if (x >= 0f && y >= 0f && x < patch.Width && y < patch.Height) sum = sum.Plus(patch[(int)x, (int)y]);
            }
            sums[i] = sum;
        }

        // Points that are at least half covered; fewer will do for a drawing of thin lines, which would vanish.
        float least = 0.5f * samples * samples;
        while (least > 0.1f * samples * samples && sums.Count(s => s.Opacity >= least) < sums.Length / 8f) least /= 2f;
        return [.. sums.Select(s => s.Opacity >= least ? s.Times(1f / s.Opacity) with { Opacity = 1f } : default)];
    }

    /// <summary>
    /// Photographs are mostly of medium brightness. LEDs in the dark look best when the brightest places are as
    /// bright as they can be, and pale colours turn white on them.
    /// </summary>
    private static void Brighten(Light[][] frames)
    {
        float[] brightest = [.. frames.SelectMany(f => f).Where(p => p.Opacity > 0f).Select(p => Math.Max(p.R, Math.Max(p.G, p.B))).Order()];
        if (brightest.Length == 0) return;
        float gain = Math.Clamp(1f / Math.Max(brightest[(int)(0.97f * (brightest.Length - 1))], 0.001f), 1f, MostGain);
        foreach (Light[] points in frames)
        {
            for (int i = 0; i < points.Length; ++i)
            {
                if (points[i].Opacity > 0f) points[i] = points[i].Times(gain).Stronger(Strength);
            }
        }
    }

    private readonly record struct Box(float X, float Y, float Width, float Height)
    {
        /// <summary>The square in the middle of it.</summary>
        public Box Square()
        {
            float side = Math.Min(Width, Height);
            return new Box(X + 0.5f * (Width - side), Y + 0.5f * (Height - side), side, side);
        }
    }
}

/// <summary>Amounts of light from 0 to 1, multiplied by how opaque the place is.</summary>
internal readonly record struct Light(float R, float G, float B, float Opacity)
{
    public Light Plus(Light other) => new(R + other.R, G + other.G, B + other.B, Opacity + other.Opacity);
    public Light Times(float factor) => new(R * factor, G * factor, B * factor, Math.Min(Opacity * factor, 1f));

    /// <summary>How different two colours look, about 0 to 1.</summary>
    public float Difference(Light other) =>
        Math.Max(MathF.Abs(Eye(R) - Eye(other.R)), Math.Max(MathF.Abs(Eye(G) - Eye(other.G)), MathF.Abs(Eye(B) - Eye(other.B))));

    /// <summary>Further away from the grey of the same brightness.</summary>
    public Light Stronger(float factor)
    {
        float grey = 0.2126f * R + 0.7152f * G + 0.0722f * B;
        return new Light(Channel(R), Channel(G), Channel(B), Opacity);

        float Channel(float v) => Math.Clamp(grey + factor * (v - grey), 0f, 1f);
    }

    /// <summary>0xRRGGBB, as an LED gets it.</summary>
    public int ToHex() => Whole(R) << 16 | Whole(G) << 8 | Whole(B);

    private static int Whole(float v) => (int)MathF.Round(255f * Math.Clamp(v, 0f, 1f));

    public static float Eye(float light) => MathF.Pow(Math.Max(light, 0f), 0.45f);
}

/// <summary>A picture made smaller, in amounts of light.</summary>
internal sealed class Patch(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public Light[] Pixels { get; } = new Light[width * height];

    public Light this[int x, int y]
    {
        get => Pixels[y * Width + x];
        set => Pixels[y * Width + x] = value;
    }

    /// <summary>Each pixel is the average of the area it stands for; pictures that are small already stay as they are.</summary>
    public static Patch Of(Artwork picture, int side)
    {
        float scale = Math.Max(1f, Math.Max(picture.Width, picture.Height) / (float)side);
        var patch = new Patch(Math.Max(1, (int)MathF.Round(picture.Width / scale)), Math.Max(1, (int)MathF.Round(picture.Height / scale)));
        for (int y = 0; y < patch.Height; ++y)
        {
            (int top, int bottom) = Range(y, patch.Height, picture.Height);
            for (int x = 0; x < patch.Width; ++x)
            {
                (int left, int right) = Range(x, patch.Width, picture.Width);
                float r = 0f, g = 0f, b = 0f, opacity = 0f;
                for (int v = top; v < bottom; ++v)
                {
                    int from = 4 * (v * picture.Width + left);
                    for (int u = left; u < right; ++u, from += 4)
                    {
                        float opaque = picture.Rgba[from + 3] / 255f;
                        r += opaque * Photo.Linear[picture.Rgba[from]];
                        g += opaque * Photo.Linear[picture.Rgba[from + 1]];
                        b += opaque * Photo.Linear[picture.Rgba[from + 2]];
                        opacity += opaque;
                    }
                }
                float share = 1f / ((bottom - top) * (right - left));
                patch[x, y] = new Light(r * share, g * share, b * share, opacity * share);
            }
        }
        return patch;

        static (int, int) Range(int index, int count, int length)
        {
            int from = (int)((long)index * length / count), to = (int)((long)(index + 1) * length / count);
            return (from, Math.Max(to, from + 1));
        }
    }
}
