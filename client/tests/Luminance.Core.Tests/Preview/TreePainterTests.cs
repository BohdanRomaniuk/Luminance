using Luminance.Core.Effects;
using Luminance.Core.Mapping;
using Luminance.Core.Preview;

namespace Luminance.Core.Tests.Preview;

public sealed class TreePainterTests
{
    private static readonly LedMap Map = LedMap.Guess(60, 5);
    private readonly TreeProjection _view = new();
    private readonly TreePainter _painter = new();
    private readonly LightColor[] _colors = new LightColor[60];

    public TreePainterTests() => _view.Set(Map, 200, 260, turn: 0.1f);

    private (int R, int G, int B) At(float x, float y)
    {
        int i = 4 * ((int)MathF.Round(y) * _painter.Width + (int)MathF.Round(x));
        return (_painter.Pixels[i], _painter.Pixels[i + 1], _painter.Pixels[i + 2]);
    }

    private (int R, int G, int B) At(int led) => At(_view.Project(Map[led]).X, _view.Project(Map[led]).Y);

    [Fact]
    public void A_lit_led_glows_in_its_colour_and_the_others_stay_dark()
    {
        _colors[40] = new LightColor(0, 255, 0);
        _painter.Paint(Map, _view, _colors);
        Assert.Equal((200, 260, 4 * 200 * 260), (_painter.Width, _painter.Height, _painter.Pixels.Length));
        (int r, int g, int b) = At(40);
        Assert.True(g > 150 && g > 2 * r && g > 2 * b, $"{r} {g} {b}");
        Assert.All([5, 20, 58], led => Assert.True(At(led) is { R: < 125, G: < 125, B: < 125 }, $"{At(led)}"));
        Assert.Equal((13, 18, 22), At(2, 2));    // the page behind the tree
    }

    [Fact]
    public void Leds_behind_the_tree_are_fainter()
    {
        int front = Enumerable.Range(0, 30).MaxBy(i => _view.Project(Map[i]).Near), back = Enumerable.Range(0, 30).MinBy(i => _view.Project(Map[i]).Near);
        _colors[front] = _colors[back] = new LightColor(120, 0, 0);
        _painter.Paint(Map, _view, _colors);
        Assert.True(At(front).R > At(back).R + 30, $"{At(front)} {At(back)}");
    }

    [Fact]
    public void Nothing_breaks_at_the_edge_of_the_picture()
    {
        Array.Fill(_colors, new LightColor(255, 255, 255));
        _view.Set(Map, 90, 70, turn: 0.4f, tilt: 0.1f, zoom: 6f, shiftX: 40, shiftY: -100);
        _painter.Paint(Map, _view, _colors);
        _painter.PaintPlan(Map, _view, _colors, chosen: 12);
        Assert.Equal((90, 70), (_painter.Width, _painter.Height));
    }

    [Fact]
    public void The_plan_shows_the_colours_as_they_are()
    {
        Array.Fill(_colors, new LightColor(40, 200, 90));
        _colors[30] = new LightColor(250, 180, 60);
        _painter.PaintPlan(Map, _view, _colors, chosen: 30);
        Assert.Equal((250, 180, 60), At(30));
    }
}
