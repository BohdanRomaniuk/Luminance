using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Core.Mapping;

namespace Luminance.Core.Tests.Films;

public class SketchTests
{
    private const int Red = 0xFF0000, Blue = 0x0000FF;

    /// <summary>The present picture as letters.</summary>
    private static string[] Rows(Sketch sketch) => [.. Enumerable.Range(0, sketch.Height).Select(y => string.Concat(Enumerable.Range(0, sketch.Width).Select(x =>
        sketch[x, y] switch { Red => 'R', Blue => 'B', Sketch.Empty => '.', _ => '?' })))];

    [Fact]
    public void AQuickFingerLeavesALineWithoutGaps()
    {
        var sketch = new Sketch(6, 4);
        sketch.Line(0, 0, 5, 3, Red);
        Assert.Equal(["R.....", ".RR...", "...RR.", ".....R"], Rows(sketch));
        sketch.Line(5, 0, 5, 0, Blue);
        Assert.Equal("R....B", Rows(sketch)[0]);
        sketch.Line(1, 1, 4, 2, Sketch.Empty);
        Assert.Equal(["R....B", "......", "......", ".....R"], Rows(sketch));
    }

    [Fact]
    public void AWidePenStaysInsideThePicture()
    {
        var sketch = new Sketch(6, 4);
        sketch.Line(0, 0, 0, 0, Red, width: 3);
        sketch.Line(4, 2, 4, 2, Blue, width: 3);
        sketch.Line(-9, 9, -7, 9, Blue, width: 3);
        Assert.Equal(["RR....", "RR.BBB", "...BBB", "...BBB"], Rows(sketch));
    }

    [Fact]
    public void FillingEndsAtOtherColours()
    {
        var sketch = new Sketch(5, 4);
        sketch.Line(2, 0, 2, 3, Red);
        sketch.Fill(0, 1, Blue);
        Assert.Equal(["BBR..", "BBR..", "BBR..", "BBR.."], Rows(sketch));
        sketch.Fill(2, 2, Sketch.Empty);
        Assert.Equal(["BB...", "BB...", "BB...", "BB..."], Rows(sketch));
        sketch.Fill(7, 0, Red);
        sketch.Fill(1, 1, Blue);
        Assert.Equal(["BB...", "BB...", "BB...", "BB..."], Rows(sketch));
    }

    [Fact]
    public void APictureIsMovedFromWhereItWasWhenTheFingerTouchedIt()
    {
        var sketch = new Sketch(5, 3);
        sketch.Line(0, 0, 1, 0, Red);
        sketch.Begin();
        sketch.Shift(4, 1);    // half of it leaves the picture...
        Assert.Equal([".....", "....R", "....."], Rows(sketch));
        sketch.Shift(2, 1);    // ... and comes back with the finger
        Assert.Equal([".....", "..RR.", "....."], Rows(sketch));
        sketch.Undo();
        Assert.Equal(["RR...", ".....", "....."], Rows(sketch));
    }

    [Fact]
    public void EveryStepCanBeTakenBack()
    {
        var sketch = new Sketch(3, 1);
        Assert.False(sketch.CanUndo);
        sketch.Begin();
        sketch.Line(0, 0, 0, 0, Red);
        sketch.Line(0, 0, 1, 0, Red);    // the same stroke
        sketch.Begin();
        sketch.AddFrame();
        sketch.Begin();
        sketch.Clear();
        sketch.Begin();
        sketch.Load(Film.Sample);
        Assert.Equal(Film.Sample.Frames.Count, sketch.Frames.Count);
        sketch.Undo();
        Assert.Equal((3, 1, 2, 1), (sketch.Width, sketch.Height, sketch.Frames.Count, sketch.Current));
        Assert.Equal(["..."], Rows(sketch));
        sketch.Undo();
        Assert.Equal(["RR."], Rows(sketch));
        sketch.Undo();
        Assert.Single(sketch.Frames);
        Assert.False(sketch.IsEmpty);
        sketch.Undo();
        Assert.True(sketch.IsEmpty);
        Assert.False(sketch.CanUndo);
        sketch.Undo();    // nothing left: nothing happens
        Assert.Equal(["..."], Rows(sketch));
    }

    [Fact]
    public void ANewPictureBeginsAsACopyOfTheOneBefore()
    {
        var sketch = new Sketch(2, 1);
        sketch.Line(0, 0, 0, 0, Red);
        sketch.SetTime(250);
        sketch.AddFrame();
        sketch.Line(1, 0, 1, 0, Blue);
        Assert.Equal((2, 1), (sketch.Frames.Count, sketch.Current));
        Assert.Equal(["RB"], Rows(sketch));
        sketch.Current = 0;
        Assert.Equal(["R."], Rows(sketch));
        sketch.SetTime(700);
        Assert.Equal([700, 250], sketch.Frames.Select(f => f.Milliseconds));
        sketch.SetTime(5, all: true);
        Assert.Equal([10, 10], sketch.Frames.Select(f => f.Milliseconds));
        sketch.RemoveFrame();
        Assert.Equal(["RB"], Rows(sketch));
        sketch.RemoveFrame();    // the last one stays
        Assert.Single(sketch.Frames);
    }

    [Theory]
    [InlineData(16, 16)]
    [InlineData(32, 32)]
    public void AsManyPicturesAsFitAreAllowed(int width, int height)
    {
        var sketch = new Sketch(width, height);
        for (int i = 0; i < 1100; ++i) sketch.AddFrame();
        Assert.Equal(sketch.MostFrames, sketch.Frames.Count);

        // As many colours as there can be, in the first picture.
        sketch.Current = 0;
        for (int i = 0; i < 256; ++i) sketch.Line(i % 16, i / 16, i % 16, i / 16, i << 16 | (255 - i) << 8 | i * 7 & 255);
        Film film = sketch.ToFilm();
        Assert.InRange(film.Colors.Count, 200, Film.MaxColors);
        Assert.InRange(film.ToFile().Length, Film.MaxFileSize - 2 * width * height, Film.MaxFileSize);
    }

    [Fact]
    public void ANarrowFilmGetsMarginsAndLooksTheSameOnTheTree()
    {
        var film = new Film(2, 4, [Red, Blue], [new FilmFrame(100, [1, 0, 0, 2, 2, 2, 0, 1])]);
        var sketch = new Sketch(film);
        Assert.Equal([".R..", "..B.", ".BB.", "..R."], Rows(sketch));

        LedMap map = LedMap.Guess(300, 9);
        LightColor[] before = Colors(film), after = Colors(sketch.ToFilm());
        for (int i = 0; i < before.Length; ++i)
        {
            Assert.InRange(MathF.Abs(before[i].R - after[i].R) + MathF.Abs(before[i].G - after[i].G) + MathF.Abs(before[i].B - after[i].B), 0f, 0.01f);
        }

        LightColor[] Colors(Film shown)
        {
            var colors = new LightColor[map.Count];
            new EffectPlayer(Effect.ByKey("film")!) { Film = shown }.Draw(map, TimeSpan.Zero, colors);
            return colors;
        }
    }

    [Fact]
    public void ALongNarrowFilmKeepsItsShapeBecauseThereIsNoRoomForMargins()
    {
        var film = new Film(8, 16, [Red], [.. Enumerable.Repeat(new FilmFrame(100, new byte[128]), 200)]);
        var sketch = new Sketch(film);
        Assert.Equal((8, 16, 200), (sketch.Width, sketch.Height, sketch.Frames.Count));
        Assert.Equal(200, sketch.ToFilm().Frames.Count);
    }

    [Fact]
    public void AFilmStaysTheSameWhenItIsOnlyOpened()
    {
        Film film = new Sketch(Film.Sample).ToFilm(), again = new Sketch(film).ToFilm();
        Assert.Equal((film.Width, film.Height, film.Frames.Count), (again.Width, again.Height, again.Frames.Count));
        Assert.Equal(film.Frames.Select(f => f.Milliseconds), again.Frames.Select(f => f.Milliseconds));
        Assert.Equal(film.Colors.Order(), again.Colors.Order());
        for (int i = 0; i < film.Frames.Count; ++i)
        {
            Assert.Equal(film.Frames[i].Points.Select(p => p == 0 ? -1 : film.Colors[p - 1]), again.Frames[i].Points.Select(p => p == 0 ? -1 : again.Colors[p - 1]));
        }
        Assert.Equal(again.Id, new Sketch(again).ToFilm().Id);
    }
}
