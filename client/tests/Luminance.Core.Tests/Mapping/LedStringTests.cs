using System.Numerics;
using Luminance.Core.Mapping;

namespace Luminance.Core.Tests.Mapping;

/// <summary>A string wound evenly round a cone, of which single LEDs are hidden or seen wrongly.</summary>
public class LedStringTests
{
    private const int Leds = 200;
    private static readonly Cone Tree = new(0.3f, -0.29f);
    private static readonly Vector3 Camera = new(0f, 0.6f, 1.5f);

    private readonly Vector3[] _truth = [.. LedMap.Guess(Leds, 9).Leds.ToArray().Select(p => new Vector3(p.X, p.Y, p.Z))];
    private readonly Vector3?[] _measured;
    private readonly int[] _sides = [.. Enumerable.Repeat(2, Leds)];
    private readonly IReadOnlyList<Ray>[] _rays = [.. Enumerable.Repeat<IReadOnlyList<Ray>>([], Leds)];

    public LedStringTests() => _measured = [.. _truth.Select(p => (Vector3?)p)];

    private LedMap Map() => new LedString(_measured, _sides, _rays, Tree).ToMap(MapView.AllSides, 1);

    private void SeenOnlyOnce(int led, Vector3 at)
    {
        _measured[led] = null;
        _sides[led] = 1;
        _rays[led] = [new Ray(Camera, at - Camera)];
    }

    private void NeverSeen(int led)
    {
        _measured[led] = null;
        _sides[led] = 0;
    }

    private static float Off(LedPosition led, Vector3 truth) => Vector3.Distance(new Vector3(led.X, led.Y, led.Z), truth);

    [Fact]
    public void MeasuredLedsStayWhereTheyAre()
    {
        LedMap map = Map();
        Assert.All(map.Leds.ToArray(), p => Assert.True(Off(p, _truth[p.Index]) < 0.002f, $"LED {p.Index} moved by {Off(p, _truth[p.Index])}"));
        Assert.All(map.Leds.ToArray(), p => Assert.Equal(LedFlags.None, p.Flags));
        Assert.Equal(0.3f, map.BaseRadius, 0.01f);
        Assert.InRange(map.Spacing, 0.02f, 0.08f);
    }

    [Fact]
    public void ReflectionBelowTheTreeDoesNotChangeTheHeights()
    {
        // Near enough to its neighbours to be believed: 0.08 is one and a half pieces of wire.
        int led = Enumerable.Range(4, 20).First(i => _truth[i].Z > 0.2f);
        SeenOnlyOnce(led, _truth[led] with { Y = _truth[led].Y - 0.08f });
        LedMap map = Map();
        Assert.True(Off(map[1], _truth[1]) < 0.01f);
        Assert.True(Off(map[Leds / 2], _truth[Leds / 2]) < 0.01f);
        Assert.InRange(map[led].Y, 0f, 1f);
    }

    [Fact]
    public void NeighboursDecideHowDeepAnLedHangs()
    {
        // Seen through the tree: the same line of sight meets the front and the back.
        int[] back = [.. Enumerable.Range(20, 100).Where(i => _truth[i].Z < -0.05f && i % 5 == 0)];
        Assert.NotEmpty(back);
        foreach (int led in back) SeenOnlyOnce(led, _truth[led]);
        LedMap map = Map();
        foreach (int led in back)
        {
            Assert.Equal(LedFlags.DepthGuessed, map[led].Flags);
            Assert.True(map[led].Z < 0f, $"LED {led} was put in front");
            Assert.True(Off(map[led], _truth[led]) < 0.06f, $"LED {led} is {Off(map[led], _truth[led])} off");
        }
    }

    [Fact]
    public void LedThatIsTooFarFromItsNeighboursIsNotBelieved()
    {
        _measured[70] = _truth[70] with { Y = _truth[70].Y + 0.4f };
        LedMap map = Map();
        Assert.Equal(LedFlags.Interpolated, map[70].Flags);
        Assert.True(Off(map[70], _truth[70]) < 0.02f);
        Assert.Equal(LedFlags.None, map[69].Flags);
        Assert.Equal(LedFlags.None, map[71].Flags);
    }

    [Fact]
    public void GapsAreFilledAlongTheWire()
    {
        // Half a winding that nobody has seen: the short way would be right through the tree.
        int first = Enumerable.Range(10, 30).First(i => _truth[i].Z < 0f && _truth[i - 1].Z >= 0f);
        int last = Enumerable.Range(first, 40).First(i => _truth[i].Z >= 0f) - 1;
        Assert.InRange(last - first, 8, 30);
        for (int i = first; i <= last; ++i) NeverSeen(i);
        LedMap map = Map();
        for (int i = first; i <= last; ++i)
        {
            Assert.True(map[i].Flags.HasFlag(LedFlags.Interpolated));
            Assert.True(Off(map[i], _truth[i]) < 0.12f, $"LED {i} is {Off(map[i], _truth[i])} off");
        }
        Assert.False(map[first].Flags.HasFlag(LedFlags.Unknown));
        Assert.True(map[(first + last) / 2].Flags.HasFlag(LedFlags.Unknown));
    }

    [Fact]
    public void EndsOfTheStringAreContinued()
    {
        for (int i = 0; i < 4; ++i)
        {
            NeverSeen(i);
            NeverSeen(Leds - 1 - i);
        }
        LedMap map = Map();
        for (int i = 0; i < 4; ++i)
        {
            Assert.True(Off(map[i], _truth[i]) < 0.1f, $"LED {i} is {Off(map[i], _truth[i])} off");
            Assert.Equal(LedFlags.Interpolated, map[i].Flags);
            Assert.InRange(map[Leds - 1 - i].Y, 0.9f, 1f);
        }
    }
}
