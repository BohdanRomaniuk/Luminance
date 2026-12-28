using Luminance.Core.Films;

namespace Luminance.Core.Tests.Films;

public class FilmMakerTests
{
    private static readonly int White = unchecked((int)0xFFFFFFFF), Red = unchecked((int)0xFFC81E1E), Clear = 0x00FFFFFF;

    /// <summary>A picture from a formula that gives 0xAARRGGBB.</summary>
    private static Artwork Paint(int width, int height, Func<int, int, int> color)
    {
        var rgba = new byte[4 * width * height];
        for (int i = 0; i < width * height; ++i)
        {
            int c = color(i % width, i / width);
            (rgba[4 * i], rgba[4 * i + 1], rgba[4 * i + 2], rgba[4 * i + 3]) = ((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24));
        }
        return new Artwork(width, height, rgba);
    }

    private static bool Disc(int x, int y, float middleX, float middleY, float radius) =>
        (x - middleX) * (x - middleX) + (y - middleY) * (y - middleY) < radius * radius;

    private static int[] Colors(Film film, int frame = 0) => [.. film.Frames[frame].Points.Select(p => p == 0 ? -1 : film.Colors[p - 1])];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASubjectOnAnEvenGroundIsCutOutAndFillsThePicture(bool paper)
    {
        // A red disc in a corner of a large sheet, either of white paper or transparent.
        Film film = FilmMaker.Make(Paint(400, 300, (x, y) => Disc(x, y, 90, 80, 50) ? Red : paper ? White : Clear));
        Assert.Equal((16, 16), (film.Width, film.Height));
        int[] colors = Colors(film);
        Assert.Equal(-1, colors[0]);
        Assert.Equal(-1, colors[^1]);
        Assert.NotEqual(-1, colors[8]);
        Assert.InRange(colors.Count(c => c >= 0), 180, 220);    // 201 is the area of a disc with a diameter of 16
        int middle = colors[8 * 16 + 8];
        Assert.True((middle >> 16) == 255 && (middle & 0xFFFF) == 0, $"{middle:X6}");    // bright, and stronger than in the photograph
        Assert.Equal(film.ToFile(), Film.FromFile(film.ToFile()).ToFile());
    }

    [Fact]
    public void TheGroundStaysIfItIsWanted()
    {
        Film film = FilmMaker.Make(Paint(400, 300, (x, y) => Disc(x, y, 200, 150, 50) ? Red : White), cutOut: false);
        Assert.Equal((16, 16), (film.Width, film.Height));
        Assert.DoesNotContain(-1, Colors(film));
    }

    [Fact]
    public void AWhiteSubjectOnWhitePaperIsToldApartByItsFaintEdge()
    {
        int edge = unchecked((int)0xFFE4E4E4);
        Film film = FilmMaker.Make(Paint(300, 300, (x, y) => Disc(x, y, 150, 150, 100) && !Disc(x, y, 150, 150, 92) ? edge : White));
        Assert.InRange(Colors(film).Count(c => c >= 0), 160, 220);
        Assert.Equal(-1, Colors(film)[0]);
    }

    [Fact]
    public void ASubjectMayTouchTheLowerEdge()
    {
        // Somebody in front of a wall, shown down to the shoulders.
        Film film = FilmMaker.Make(Paint(300, 400, (x, y) => Disc(x, y, 150, 150, 70) || y > 260 && Disc(x, y, 150, 400, 150) ? Red : unchecked((int)0xFFD8D2C6)));
        int[] colors = Colors(film);
        Assert.Equal(-1, colors[0]);
        Assert.Equal(-1, colors[film.Width - 1]);
        Assert.All(colors.Where(c => c >= 0), c => Assert.True((c & 0xFFFF) == 0, $"{c:X6}"));    // nothing of the wall
        Assert.DoesNotContain(-1, colors[^(film.Width - 2)..^2]);
    }

    [Fact]
    public void AnUnevenGroundIsKeptAndTheMiddleOfThePictureShown()
    {
        Film film = FilmMaker.Make(Paint(640, 320, (x, y) => unchecked((int)0xFF000000) | (x < 160 || x >= 480 ? 0x0000FF : (y & 255) << 8 | 0x400000)));
        Assert.Equal((16, 16), (film.Width, film.Height));
        Assert.All(Colors(film), c => Assert.True(c >= 0 && (c & 255) < 40, $"{c:X6}"));    // nothing of the blue sides
    }

    [Fact]
    public void ADrawingOfThinLinesDoesNotVanish()
    {
        Film film = FilmMaker.Make(Paint(400, 400, (x, y) => Math.Abs(x - y) < 5 || Math.Abs(x + y - 400) < 5 ? Red : White));
        Assert.InRange(Colors(film).Count(c => c >= 0), 16, 100);
    }

    [Fact]
    public void ALongAndThinSubjectKeepsItsProportions()
    {
        Film film = FilmMaker.Make(Paint(500, 500, (x, y) => x is >= 200 and < 250 && y is >= 50 and < 450 ? Red : White));
        Assert.Equal((2, 16), (film.Width, film.Height));
        Assert.DoesNotContain(-1, Colors(film));
    }

    [Fact]
    public void AMovingSubjectStaysInsideTheSameFrame()
    {
        ArtworkFrame[] frames = [.. Enumerable.Range(0, 5).Select(i => new ArtworkFrame(Paint(320, 100, (x, y) => Disc(x, y, 60 + 50 * i, 50, 20) ? Red : White), 40 + i))];
        Film film = FilmMaker.Make(frames);
        Assert.Equal((16, 3), (film.Width, film.Height));    // 240 x 40
        Assert.Equal([40, 41, 42, 43, 44], film.Frames.Select(f => f.Milliseconds));
        double[] middles = [.. Enumerable.Range(0, 5).Select(i => Colors(film, i).Select((c, n) => (c, X: n % 16)).Where(p => p.c >= 0).Average(p => p.X))];
        Assert.All(middles.Zip(middles.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 2.5, 4.2));    // 50 pixels are 3.3 points
    }

    [Fact]
    public void EqualPicturesBecomeOne()
    {
        Artwork red = Paint(60, 60, (x, y) => Disc(x, y, 30, 30, 20) ? Red : White), bar = Paint(60, 60, (x, y) => x is > 10 and < 50 && y is > 10 and < 50 && (x < 30 || y < 30) ? Red : White);
        Film film = FilmMaker.Make([new(red, 100), new(red, 100), new(bar, 100), new(red, 50)]);
        Assert.Equal([200, 100, 50], film.Frames.Select(f => f.Milliseconds));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(32)]
    public void ALongAnimationFitsInTheControllerAndKeepsItsLength(int side)
    {
        // Every picture is different, and there are more of them than have room.
        IEnumerable<ArtworkFrame> frames = Enumerable.Range(0, 333).Select(i => new ArtworkFrame(Paint(48, 48, (x, y) => unchecked((int)0xFF000000) | (x * 5 + i * 3 & 255) << 16 | (y * 5 & 255) << 8 | i & 255), 30));
        Film film = FilmMaker.Make(frames, side);
        Assert.InRange(film.ToFile().Length, Film.MaxFileSize / 3, Film.MaxFileSize);
        Assert.Equal(333 * 30, film.Frames.Sum(f => f.Milliseconds));
        Assert.InRange(film.Colors.Count, 200, Film.MaxColors);
    }

    [Fact]
    public void FewColoursStandForMany()
    {
        // 256 points in 256 different colours, one more than a film can have.
        Film film = FilmMaker.Make(Paint(16, 16, (x, y) => unchecked((int)0xFF000000) | (x * 17) << 16 | (y * 17) << 8 | 128), cutOut: false);
        Assert.InRange(film.Colors.Count, 200, Film.MaxColors);
        int[] colors = Colors(film);
        for (int i = 1; i < 16; ++i) Assert.True((colors[i] >> 16) >= (colors[i - 1] >> 16), "red must rise from left to right");
    }

    [Fact]
    public void APictureWithNothingOnItIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => FilmMaker.Make(Paint(50, 50, (_, _) => White)));
        Assert.Throws<InvalidDataException>(() => FilmMaker.Make(Paint(50, 50, (_, _) => Clear)));
        Assert.Throws<InvalidDataException>(() => FilmMaker.Make([]));
    }
}
