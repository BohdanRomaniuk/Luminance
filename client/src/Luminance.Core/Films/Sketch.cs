namespace Luminance.Core.Films;

/// <summary>One picture of a <see cref="Sketch"/>: 0xRRGGBB for each point as the LEDs get it, or <see cref="Sketch.Empty"/>.</summary>
public sealed record SketchFrame(int[] Points, int Milliseconds);

/// <summary>A film that is being drawn, picture by picture. Every change can be taken back.</summary>
public sealed class Sketch
{
    /// <summary>A point without a colour: the ground of the effect is seen there.</summary>
    public const int Empty = -1;

    /// <summary>How long a picture is shown until somebody decides otherwise.</summary>
    public const int UsualMilliseconds = 400;

    private const int MostSteps = 200;

    private readonly List<State> _before = [];
    private State _now;

    private sealed record State(int Width, int Height, IReadOnlyList<SketchFrame> Frames, int Current);

    /// <summary>Begins with one empty picture.</summary>
    public Sketch(int width = FilmMaker.UsualSide, int height = FilmMaker.UsualSide) =>
        _now = new State(width, height, [new SketchFrame([.. Enumerable.Repeat(Empty, width * height)], UsualMilliseconds)], 0);

    /// <summary>Begins with a film. A narrow or a flat one gets margins, so that there is room for drawing on all sides.</summary>
    public Sketch(Film film) => _now = StateOf(film);

    public int Width => _now.Width;
    public int Height => _now.Height;
    public IReadOnlyList<SketchFrame> Frames => _now.Frames;

    /// <summary>Number of the picture that is being drawn. Choosing another one is not a step of its own.</summary>
    public int Current
    {
        get => _now.Current;
        set => _now = _now with { Current = Math.Clamp(value, 0, _now.Frames.Count - 1) };
    }

    public SketchFrame Frame => _now.Frames[_now.Current];
    public int this[int x, int y] => Frame.Points[y * Width + x];

    public bool CanUndo => _before.Count > 0;

    /// <summary>Whether there is nothing to see in any picture.</summary>
    public bool IsEmpty => Frames.All(f => f.Points.All(p => p < 0));

    /// <summary>As many pictures of this size fit into the controller.</summary>
    public int MostFrames => MostOf(Width, Height);

    private static int MostOf(int width, int height) => Math.Min(Film.MaxFrames, (Film.MaxFileSize - Film.SizeOf(0, 0, Film.MaxColors, 0)) / (2 + width * height));

    /// <summary>What follows is one step: <see cref="Undo"/> takes back all of it, up to here.</summary>
    public void Begin()
    {
        if (_before.Count == MostSteps) _before.RemoveAt(0);
        _before.Add(_now);
    }

    public void Undo()
    {
        if (!CanUndo) return;
        _now = _before[^1];
        _before.RemoveAt(_before.Count - 1);
    }

    /// <summary>Draws a line, with a pen that is so many points wide.</summary>
    /// <param name="color">0xRRGGBB, or <see cref="Empty"/> to rub out.</param>
    public void Line(int fromX, int fromY, int toX, int toY, int color, int width = 1)
    {
        int[] points = [.. Frame.Points];
        int steps = Math.Max(Math.Max(Math.Abs(toX - fromX), Math.Abs(toY - fromY)), 1);
        for (int i = 0; i <= steps; ++i)
        {
            int left = Between(fromX, toX) - (width - 1) / 2, top = Between(fromY, toY) - (width - 1) / 2;
            for (int y = Math.Max(top, 0); y < Math.Min(top + width, Height); ++y)
            {
                for (int x = Math.Max(left, 0); x < Math.Min(left + width, Width); ++x) points[y * Width + x] = color;
            }

            int Between(int from, int to) => (int)MathF.Round(from + (to - from) * (float)i / steps);
        }
        Replace(points);
    }

    /// <summary>Gives a colour to a point and to all of the same colour that are connected with it.</summary>
    public void Fill(int x, int y, int color)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height || this[x, y] == color) return;
        int[] points = [.. Frame.Points];
        int old = points[y * Width + x];
        var open = new Stack<(int X, int Y)>([(x, y)]);
        while (open.TryPop(out (int X, int Y) p))
        {
            if (p.X < 0 || p.Y < 0 || p.X >= Width || p.Y >= Height || points[p.Y * Width + p.X] != old) continue;
            points[p.Y * Width + p.X] = color;
            open.Push((p.X - 1, p.Y));
            open.Push((p.X + 1, p.Y));
            open.Push((p.X, p.Y - 1));
            open.Push((p.X, p.Y + 1));
        }
        Replace(points);
    }

    /// <summary>Moves the picture as it was at <see cref="Begin"/>. What leaves it on one side does not come back on the other.</summary>
    public void Shift(int right, int down)
    {
        State from = CanUndo ? _before[^1] : _now;
        int[] before = from.Frames[from.Current].Points, points = new int[before.Length];
        for (int y = 0; y < Height; ++y)
        {
            for (int x = 0; x < Width; ++x)
            {
                (int fromX, int fromY) = (x - right, y - down);
                points[y * Width + x] = fromX >= 0 && fromY >= 0 && fromX < Width && fromY < Height ? before[fromY * Width + fromX] : Empty;
            }
        }
        Replace(points);
    }

    /// <summary>Empties the present picture.</summary>
    public void Clear() => Replace([.. Enumerable.Repeat(Empty, Width * Height)]);

    /// <summary>Puts a copy of the present picture behind it and goes there. Nothing happens if there is no room left.</summary>
    public void AddFrame()
    {
        if (Frames.Count >= MostFrames) return;
        var frames = new List<SketchFrame>(Frames);
        frames.Insert(Current + 1, Frame);
        _now = _now with { Frames = frames, Current = Current + 1 };
    }

    /// <summary>Takes the present picture away, unless it is the only one.</summary>
    public void RemoveFrame()
    {
        if (Frames.Count == 1) return;
        var frames = new List<SketchFrame>(Frames);
        frames.RemoveAt(Current);
        _now = _now with { Frames = frames, Current = Math.Min(Current, frames.Count - 1) };
    }

    /// <summary>How long the present picture is shown.</summary>
    /// <param name="all">All other pictures as well.</param>
    public void SetTime(int milliseconds, bool all = false)
    {
        milliseconds = Math.Clamp(milliseconds, Film.MinMilliseconds, Film.MaxMilliseconds);
        _now = _now with { Frames = [.. Frames.Select((f, i) => all || i == Current ? f with { Milliseconds = milliseconds } : f)] };
    }

    /// <summary>Puts a film in the place of everything.</summary>
    public void Load(Film film) => _now = StateOf(film);

    /// <summary>The film as the controller gets it.</summary>
    public Film ToFilm()
    {
        (int[] colors, byte[][] numbers) = ColorReducer.Reduce([.. Frames.Select(f => f.Points)], Film.MaxColors);
        return new Film(Width, Height, colors, [.. Frames.Select((f, i) => new FilmFrame(f.Milliseconds, numbers[i]))]);
    }

    private void Replace(int[] points) => _now = _now with { Frames = [.. Frames.Select((f, i) => i == Current ? f with { Points = points } : f)] };

    private static State StateOf(Film film)
    {
        // The longer side decides how large a film is on the tree, so the margins change nothing there.
        int side = Math.Max(film.Width, film.Height);
        (int width, int height) = film.Frames.Count <= MostOf(side, side) ? (side, side) : (film.Width, film.Height);
        int left = (width - film.Width) / 2, top = (height - film.Height) / 2;
        return new State(width, height, [.. film.Frames.Select(f => new SketchFrame(PointsOf(f), f.Milliseconds))], 0);

        int[] PointsOf(FilmFrame frame)
        {
            int[] points = [.. Enumerable.Repeat(Empty, width * height)];
            for (int i = 0; i < frame.Points.Length; ++i)
            {
                if (frame.Points[i] != 0) points[(top + i / film.Width) * width + left + i % film.Width] = film.Colors[frame.Points[i] - 1];
            }
            return points;
        }
    }
}
