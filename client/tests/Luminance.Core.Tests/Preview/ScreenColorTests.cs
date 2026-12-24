using Luminance.Core.Effects;
using Luminance.Core.Preview;

namespace Luminance.Core.Tests.Preview;

public sealed class ScreenColorTests
{
    [Theory]
    [InlineData(0f, 1f, 1f, 0xFF0000)]
    [InlineData(1 / 3f, 1f, 1f, 0x00FF00)]
    [InlineData(2 / 3f, 1f, 1f, 0x0000FF)]
    [InlineData(1 / 6f, 1f, 1f, 0xFFFF00)]
    [InlineData(0.4f, 0f, 1f, 0xFFFFFF)]
    [InlineData(0.4f, 0f, 0f, 0x000000)]
    [InlineData(0f, 0.5f, 0.5f, 0x804040)]
    public void Hues_are_where_they_belong(float hue, float strength, float brightness, int expected) =>
        Assert.Equal(expected, ScreenColor.ToHex(ScreenColor.FromHue(hue, strength, brightness)));

    [Theory]
    [InlineData(0xFFBE82)]
    [InlineData(0x12EE07)]
    [InlineData(0x0300FF)]
    [InlineData(0xFF0010)]
    [InlineData(0x777777)]
    [InlineData(0x000000)]
    public void The_way_there_and_back_leads_to_the_same_colour(int rgb)
    {
        (float hue, float strength, float brightness) = ScreenColor.ToHue(LightColor.FromHex(rgb));
        Assert.Equal(rgb, ScreenColor.ToHex(ScreenColor.FromHue(hue, strength, brightness)));
    }

    [Fact]
    public void Dim_leds_look_brighter_than_their_numbers()
    {
        LightColor shown = ScreenColor.Of(new LightColor(255, 60, 0));
        Assert.Equal(255, shown.R);
        Assert.Equal(0, shown.B);
        Assert.InRange(shown.G, 125, 140);
    }
}
