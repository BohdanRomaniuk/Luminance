using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Simulation;

namespace Luminance.Core.Tests.Imaging;

public class ViewReaderTests
{
    private static readonly CameraSettings HandHeld = new()
    {
        Shake = 6,
        Gain = 120,
        FullWell = 600,
        Crosstalk = 0.3f,
        Room = 0.03f,
        Bleed = 0.15f,
    };

    [Theory]
    [InlineData(100)]
    [InlineData(300)]
    [InlineData(600)]
    public void PhoneAtRest(int leds)
    {
        var scene = new Scene(leds, 1);
        ViewReading reading = new ViewReader(scene.Series).Read(scene.TakeAll());
        Assert.Equal(ViewQuality.Good, reading.Quality);
        Assert.True(scene.Found(reading) > 0.88, $"{scene.Found(reading):P0} found");
        Assert.True(scene.Elsewhere(reading) < 0.12, $"{scene.Elsewhere(reading):P0} elsewhere");
        Assert.True(reading.Movement < 0.3f);
    }

    [Fact]
    public void PhoneHeldByHandInALitRoom()
    {
        var scene = new Scene(300, 2, settings: HandHeld);
        ViewReading reading = new ViewReader(scene.Series).Read(scene.TakeAll());
        Assert.Equal(ViewQuality.Good, reading.Quality);
        Assert.InRange(reading.Movement, 2f, 60f);
        Assert.True(reading.Leds.Count > 110, $"{reading.Leds.Count} found");
    }

    [Theory]
    [InlineData(1, 0, 2)]
    [InlineData(2, 0, 1)]
    public void StringWithAnotherOrderOfColors(int red, int green, int blue)
    {
        var scene = new Scene(200, 3);
        ViewReading reading = new ViewReader(scene.Series).Read(scene.TakeAll([red, green, blue]));
        Assert.Equal(ViewQuality.Good, reading.Quality);
        Assert.True(scene.Found(reading) > 0.88, $"{scene.Found(reading):P0} found");
        Assert.True(scene.Elsewhere(reading) < 0.12, $"{scene.Elsewhere(reading):P0} elsewhere");
    }

    [Fact]
    public void LedsThatStayDark()
    {
        var scene = new Scene(100, 4, settings: new CameraSettings { Gain = 0f });
        ViewReading reading = new ViewReader(scene.Series).Read(scene.TakeAll());
        Assert.Equal(ViewQuality.TooFewSpots, reading.Quality);
        Assert.Empty(reading.Leds);
    }

    [Fact]
    public void PicturesInTheWrongOrderAreNotReadWrongly()
    {
        // As if the phone had missed one picture and all later ones were shifted by one.
        var scene = new Scene(200, 5);
        Photo[] photos = scene.TakeAll();
        for (int i = ScanSeries.FirstCode + 2; i + 1 < photos.Length; ++i) (photos[i], photos[i + 1]) = (photos[i + 1], photos[i]);
        ViewReading reading = new ViewReader(scene.Series).Read(photos);
        Assert.Equal(ViewQuality.Unreadable, reading.Quality);
    }

    [Fact]
    public void PhoneThatWasTurnedAway()
    {
        var scene = new Scene(100, 6);
        Photo[] photos = scene.TakeAll();
        var other = new Scene(100, 7);
        Photo[] elsewhere = other.TakeAll();
        for (int i = 11; i < photos.Length; ++i) photos[i] = elsewhere[i];
        ViewReading reading = new ViewReader(scene.Series).Read(photos);
        Assert.NotEqual(ViewQuality.Good, reading.Quality);
    }

    [Fact]
    public void FrameIsTurnedUpright()
    {
        // 3 x 2 pixels with some bytes left over at the end of each row; red tells the pixels apart.
        const int width = 3, height = 2, row = 16;
        var frame = new byte[row * height];
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x) frame[y * row + 4 * x] = (byte)(10 * y + x + 1);
        }

        Assert.Equal([1, 2, 3, 11, 12, 13], Reds(0, 3));
        Assert.Equal([11, 1, 12, 2, 13, 3], Reds(90, 2));
        Assert.Equal([13, 12, 11, 3, 2, 1], Reds(180, 3));
        Assert.Equal([3, 13, 2, 12, 1, 11], Reds(270, 2));

        int[] Reds(int rotation, int expectedWidth)
        {
            Photo photo = Photo.FromRgba(frame, width, height, row, rotation);
            Assert.Equal(expectedWidth, photo.Width);
            return [.. Enumerable.Range(0, width * height).Select(i => (int)photo.Rgb[3 * i])];
        }
    }
}
