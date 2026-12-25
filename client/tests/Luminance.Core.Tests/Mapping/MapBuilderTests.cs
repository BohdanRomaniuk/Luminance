using System.Numerics;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Core.Tests.Imaging;

namespace Luminance.Core.Tests.Mapping;

public class MapBuilderTests
{
    private const int Leds = 300;

    /// <summary>Distance of every LED from where it really is, in heights of the tree, sorted.</summary>
    private static float[] Errors(LedMap map, VirtualTree tree, float turn, Func<LedPosition, bool>? only = null)
    {
        float low = tree.Leds.Min(p => p.Y), scale = 1f / (tree.Leds.Max(p => p.Y) - low);
        var back = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.Tau * turn);
        return
        [
            .. map.Leds.ToArray().Where(p => only?.Invoke(p) ?? true).Select(p =>
            {
                Vector3 q = Vector3.Transform(tree.Leds[p.Index], back) * scale;
                return Vector3.Distance(new Vector3(p.X, p.Y, p.Z), q with { Y = q.Y - low * scale });
            }).Order(),
        ];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void FourViewsRoundTheTree(int seed)
    {
        VirtualTree tree = VirtualTree.Create(Leds, seed);
        float[] turns = [0.3f, 0.56f, 0.79f, 0.07f];
        MapResult result = MapBuilder.Build(Leds, [.. turns.Select((t, i) => Scene.Perfect(tree, t, 10 * seed + i))], 9);

        Assert.Equal(9u, result.Map.Id);
        Assert.Equal(MapView.AllSides, result.Map.View);
        Assert.True(result.Coverage > 0.9, $"{result.Coverage:P0} seen");
        Assert.DoesNotContain(null, result.Places);
        for (int i = 0; i < turns.Length; ++i)
            Assert.Equal(0, MathF.IEEERemainder(result.Places[i]!.Value.Turn - (turns[i] - turns[0]), 1f), 0.01f);

        // The tree is 1.8 m high: 0.01 are 1.8 cm.
        float[] errors = Errors(result.Map, tree, turns[0]);
        Assert.True(errors[Leds / 2] < 0.015f, $"typical error {errors[Leds / 2]}");
        Assert.True(errors[Leds * 9 / 10] < 0.08f, $"90 % below {errors[Leds * 9 / 10]}");
        float[] measured = Errors(result.Map, tree, turns[0], p => p.Flags == LedFlags.None);
        Assert.True(measured.Length > Leds / 2);
        Assert.True(measured[measured.Length * 9 / 10] < 0.02f, $"measured LEDs {measured[measured.Length * 9 / 10]}");
    }

    [Fact]
    public void OneViewKeepsThePictureAsItWasSeen()
    {
        VirtualTree tree = VirtualTree.Create(Leds, 4);
        ScannedView view = Scene.Perfect(tree, 0.2f, 5);
        MapResult result = MapBuilder.Build(Leds, [view], 1);
        Assert.Equal(MapView.FrontOnly, result.Map.View);

        foreach (LedPosition led in result.Map.Leds)
        {
            if (led.Flags.HasFlag(LedFlags.Interpolated)) continue;
            Assert.Equal(LedFlags.DepthGuessed, led.Flags);
            Assert.True(view.Reading.Leds.ContainsKey(led.Index));
        }
        // What is higher or farther right in the picture must be so on the map as well.
        LedPosition[] seen = [.. result.Map.Leds.ToArray().Where(p => !p.Flags.HasFlag(LedFlags.Interpolated))];
        Assert.True(Agreement(seen, p => p.Y, p => -view.Reading.Leds[p.Index].Y) > 0.93);
        Assert.True(Agreement(seen, p => p.X, p => view.Reading.Leds[p.Index].X) > 0.98);
        Assert.True(seen.Average(p => p.Z) > 0.05);

        static double Agreement(LedPosition[] leds, Func<LedPosition, float> a, Func<LedPosition, float> b)
        {
            int same = 0, all = 0;
            for (int i = 0; i < leds.Length; ++i)
            {
                for (int j = 0; j < i; ++j, ++all)
                {
                    if ((a(leds[i]) - a(leds[j])) * (b(leds[i]) - b(leds[j])) > 0) ++same;
                }
            }
            return same / (double)all;
        }
    }

    [Fact]
    public void ViewOfAnotherTreeIsLeftOut()
    {
        VirtualTree tree = VirtualTree.Create(Leds, 6), other = VirtualTree.Create(Leds, 7);
        ScannedView[] views =
        [
            Scene.Perfect(tree, 0f, 1), Scene.Perfect(tree, 0.17f, 2), Scene.Perfect(other, 0.33f, 3), Scene.Perfect(tree, 0.5f, 4),
            Scene.Perfect(tree, 0.75f, 5),
        ];
        MapResult result = MapBuilder.Build(Leds, views, 1);
        Assert.Null(result.Places[2]);
        Assert.Equal(4, result.Places.Count(p => p is not null));
        Assert.True(Errors(result.Map, tree, 0f)[Leds / 2] < 0.015f);
    }

    [Fact]
    public void FrontStaysWhereTheFirstViewWasTaken()
    {
        // Somebody moves the tree after the first view. That view is left out, but its side is still the front for the user.
        VirtualTree before = VirtualTree.Create(Leds, 7), tree = VirtualTree.Create(Leds, 6);
        MapResult result = MapBuilder.Build(Leds, [From(before, 0f, 1), From(tree, 0.2f, 2), From(tree, 0.45f, 3), From(tree, 0.7f, 4)], 1);
        Assert.Null(result.Places[0]);
        Assert.Equal(0.2f, result.Places[1]!.Value.Turn, 0.01f);
        Assert.True(Errors(result.Map, tree, 0f)[Leds / 2] < 0.015f);

        // The sensors of the phone count from anywhere.
        static ScannedView From(VirtualTree tree, float turn, int seed) =>
            Scene.Perfect(tree, turn, seed) is var view ? view with { Viewpoint = view.Viewpoint with { Turn = 2.9f + turn } } : null!;
    }

    [Fact]
    public void ReflectionBelowTheTreeDoesNotBendTheMap()
    {
        VirtualTree tree = VirtualTree.Create(Leds, 8);
        ScannedView[] views = [.. Enumerable.Range(0, 4).Select(i => Scene.Perfect(tree, 0.25f * i, 20 + i))];
        ScannedView first = views[0];
        Dictionary<int, Spot> leds = first.Reading.Leds.ToDictionary(p => p.Key, p => p.Value);
        int mirrored = leds.Keys.First(led => led > 20);
        leds[mirrored] = new Spot(leds[mirrored].X, 1140f, 1f);
        views[0] = first with { Reading = Scene.ReadingOf(first.Reading.Width, first.Reading.Height, leds) };

        LedMap map = MapBuilder.Build(Leds, views, 1).Map;
        Assert.True(Errors(map, tree, 0f)[Leds / 2] < 0.015f);
        Assert.InRange(map[mirrored].Y, 0f, 0.4f);
    }

    [Fact]
    public void BranchesThatMovedAndNoSenseOfGravity()
    {
        VirtualTree tree = VirtualTree.Create(Leds, 9);
        ScannedView[] views =
        [
            .. Enumerable.Range(0, 4).Select(i => Scene.Perfect(tree, 0.25f * i, 30 + i, exact: 6f))
                .Select(v => v with { Viewpoint = new Viewpoint(1480f) }),
        ];
        MapResult result = MapBuilder.Build(Leds, views, 1);
        Assert.DoesNotContain(null, result.Places);
        Assert.True(Errors(result.Map, tree, 0f)[Leds / 2] < 0.04f, $"{Errors(result.Map, tree, 0f)[Leds / 2]}");
    }

    [Fact]
    public void LedsNobodyHasSeenGetAPlace()
    {
        VirtualTree tree = VirtualTree.Create(Leds, 10);
        ScannedView[] views = [.. Enumerable.Range(0, 4).Select(i => Without(Scene.Perfect(tree, 0.25f * i, 40 + i), 100, 103, 0, 299, 200, 219))];
        LedMap map = MapBuilder.Build(Leds, views, 1).Map;
        foreach (int led in new[] { 100, 101, 102, 103 })
        {
            Assert.Equal(LedFlags.Interpolated, map[led].Flags);
            float error = Vector3.Distance(At(map[led]), At(map[99]));
            Assert.True(error < 0.3f, $"LED {led} is {error} from its neighbour");
        }
        Assert.True(map[210].Flags.HasFlag(LedFlags.Unknown));
        Assert.False(map[201].Flags.HasFlag(LedFlags.Unknown));
        Assert.True(map[0].Flags.HasFlag(LedFlags.Interpolated));
        Assert.True(map[299].Flags.HasFlag(LedFlags.Interpolated));
        Assert.All(map.Leds.ToArray(), p => Assert.InRange(p.Y, 0f, 1f));
        Assert.All(map.Leds.ToArray(), p => Assert.InRange(p.Radius, 0f, 0.6f));

        static Vector3 At(LedPosition p) => new(p.X, p.Y, p.Z);

        // Hides the LEDs from the first to the second, from the third to the third ... of each pair.
        static ScannedView Without(ScannedView view, int from1, int to1, int first, int last, int from2, int to2)
        {
            Dictionary<int, Spot> leds = view.Reading.Leds
                .Where(p => !(p.Key >= from1 && p.Key <= to1) && !(p.Key >= from2 && p.Key <= to2) && p.Key != first && p.Key != last)
                .ToDictionary(p => p.Key, p => p.Value);
            return view with { Reading = Scene.ReadingOf(view.Reading.Width, view.Reading.Height, leds) };
        }
    }

    [Fact]
    public void ViewsWithoutLightsAreRefused()
    {
        VirtualTree tree = VirtualTree.Create(50, 1);
        ScannedView empty = Scene.Perfect(tree, 0f, 1) with { Reading = Scene.ReadingOf(640, 1152, []) };
        Assert.Throws<InvalidOperationException>(() => MapBuilder.Build(50, [empty], 1));
        // Next to a good view they do no harm.
        MapResult result = MapBuilder.Build(50, [empty, Scene.Perfect(tree, 0f, 2)], 1);
        Assert.Null(result.Places[0]);
        Assert.Equal(MapView.FrontOnly, result.Map.View);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void CompleteScanFromPicturesToMap(int seed)
    {
        ScannedView[] views =
        [
            .. Enumerable.Range(0, 3).AsParallel().AsOrdered().Select(i =>
            {
                var scene = new Scene(200, seed, 0.2f * i);
                return new ScannedView(new ViewReader(scene.Series).Read(scene.TakeAll()), new Viewpoint(1400f) { Up = scene.Camera.Up });
            }),
        ];
        MapResult result = MapBuilder.Build(200, views, 1);
        VirtualTree tree = VirtualTree.Create(200, seed);
        float[] measured = Errors(result.Map, tree, 0f, p => p.Flags == LedFlags.None);
        Assert.True(measured.Length > 80, $"{measured.Length} measured");
        Assert.True(measured[measured.Length / 2] < 0.03f, $"typical error {measured[measured.Length / 2]}");
    }
}
