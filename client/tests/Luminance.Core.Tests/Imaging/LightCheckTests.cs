using Luminance.Core.Imaging;

namespace Luminance.Core.Tests.Imaging;

/// <summary>The scanner finds the first frame in which the LEDs shine, and nothing else may pass for it.</summary>
public sealed class LightCheckTests
{
    private const int Width = 640, Height = 1152;

    /// <param name="windowEnds">Right edge of a bright window that the left border of the picture cuts off.</param>
    private static Photo Room(int windowEnds = 0, int leds = 0)
    {
        var photo = new Photo(Width, Height);
        Array.Fill(photo.Rgb, (byte)25);
        for (int y = 300; y < 800; ++y) photo.Rgb.AsSpan(3 * y * Width, 3 * windowEnds).Fill(240);
        for (int led = 0; led < leds; ++led)
        {
            (int left, int top) = (200 + 40 * (led % 10), 100 + 60 * (led / 10));
            for (int y = top; y < top + 5; ++y)
            {
                for (int x = left; x < left + 5; ++x) photo.Rgb[3 * (y * Width + x)] = 200;
            }
        }
        return photo;
    }

    [Fact]
    public void Leds_that_go_on_are_noticed()
    {
        Assert.True(LightCheck.Shines(Room(), Room(leds: 30)));
        Assert.False(LightCheck.Shines(Room(), Room()));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(30)]
    [InlineData(-30)]
    public void The_window_of_a_room_does_not_go_on_because_a_hand_trembles(int pixels)
    {
        Photo dark = Room(windowEnds: 130);
        Assert.False(LightCheck.Shines(dark, Room(windowEnds: 130 + pixels)));
        Assert.True(LightCheck.Shines(dark, Room(windowEnds: 130 + pixels, leds: 30)));
    }
}
