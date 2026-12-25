using Luminance.Core.Effects;
using Luminance.Core.Films;

namespace Luminance.Core.Tests.Films;

public class FilmTests
{
    /// <summary>2 x 3 points in red and blue, three pictures of 100, 300 and 200 ms.</summary>
    private static Film Small() => new(2, 3, [0xC80A14, 0x0000FA],
        [new(100, [0, 1, 2, 0, 1, 2]), new(300, [1, 1, 1, 1, 1, 1]), new(200, [2, 2, 2, 2, 2, 2])]);

    [Fact]
    public void AFileComesBackAsItWas()
    {
        Film film = Small();
        byte[] file = film.ToFile();
        Film again = Film.FromFile(file);
        Assert.Equal(Film.SizeOf(2, 3, 2, 3), file.Length);
        Assert.Equal((2, 3), (again.Width, again.Height));
        Assert.Equal(film.Colors, again.Colors);
        Assert.Equal(film.Frames.Select(f => f.Milliseconds), again.Frames.Select(f => f.Milliseconds));
        Assert.All(film.Frames.Zip(again.Frames), pair => Assert.Equal(pair.First.Points, pair.Second.Points));
        Assert.Equal(film.Id, again.Id);
        Assert.NotEqual(film.Id, Film.Sample.Id);
    }

    [Fact]
    public void EveryDamageIsNoticed()
    {
        byte[] good = Small().ToFile();
        for (int i = 0; i < good.Length; ++i)
        {
            byte[] file = [.. good];
            file[i] ^= 0x20;
            Assert.Throws<InvalidDataException>(() => Film.FromFile(file));
        }
        Assert.Throws<InvalidDataException>(() => Film.FromFile(good.AsSpan(0, 7)));
        Assert.Throws<InvalidDataException>(() => Film.FromFile(good.AsSpan(0, good.Length - 1)));
    }

    [Fact]
    public void ImpossibleFilmsCannotBeMade()
    {
        FilmFrame[] one = [new(100, [1])];
        Assert.ThrowsAny<ArgumentException>(() => new Film(0, 1, [5], [new(100, [])]));
        Assert.ThrowsAny<ArgumentException>(() => new Film(33, 1, [5], [new(100, new byte[33])]));
        Assert.ThrowsAny<ArgumentException>(() => new Film(1, 1, [], one));         // a colour it does not have
        Assert.ThrowsAny<ArgumentException>(() => new Film(2, 1, [5], one));        // too few points
        Assert.ThrowsAny<ArgumentException>(() => new Film(1, 1, [5], []));
        Assert.ThrowsAny<ArgumentException>(() => new Film(1, 1, [5], [new(9, [1])]));
        Assert.ThrowsAny<ArgumentException>(() => new Film(32, 32, [5], [.. Enumerable.Repeat(new FilmFrame(100, new byte[1024]), 32)]));
        Assert.True(new Film(32, 32, [.. Enumerable.Repeat(5, 255)], [.. Enumerable.Repeat(new FilmFrame(100, new byte[1024]), 31)]).ToFile().Length <= Film.MaxFileSize);
    }

    [Theory]
    [InlineData(0f, 0), InlineData(0.05f, 0), InlineData(0.15f, 1), InlineData(0.35f, 1), InlineData(0.45f, 2), InlineData(0.65f, 0), InlineData(60.15f, 1)]
    public void PicturesFollowEachOther(float t, int picture)
    {
        (int now, int next, float share) = Small().At(t, 0f);
        Assert.Equal((picture, (picture + 1) % 3, 0f), (now, next, share));
    }

    [Fact]
    public void OnePictureTurnsIntoTheNext()
    {
        Assert.Equal(0f, Small().At(0.24f, 0.5f).Share);
        Assert.Equal(0.5f, Small().At(0.325f, 0.5f).Share, 0.02f);
        Assert.True(Small().At(0.395f, 0.5f).Share > 0.95f);
    }

    [Fact]
    public void OutsideThePictureIsGround()
    {
        var ground = new LightColor(1, 2, 3);
        Assert.Equal(ground, Small().Point(1, -1, 0, ground));
        Assert.Equal(ground, Small().Point(1, 0, 3, ground));
        Assert.Equal(ground, Small().Point(0, 0, 0, ground));
        Assert.Equal(new LightColor(200, 10, 20), Small().Point(0, 1, 0, ground));
    }

    /// <summary>The firmware's own tests compare its example with the same file.</summary>
    [Fact]
    public void TheExampleIsTheOneOfTheController() => Assert.Equal(File.ReadAllBytes("shared/sample.film"), Film.Sample.ToFile());
}
