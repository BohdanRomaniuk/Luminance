using System.Numerics;
using Luminance.Core.Mapping;
using Luminance.Device.Demo;
using Luminance.Device.Scanning;

namespace Luminance.Device.Tests.Scanning;

/// <summary>From the first photo to the map in the controller, on a tree whose LEDs are known.</summary>
public sealed class CompleteScanTests
{
    [Fact]
    public async Task Four_views_give_the_map_of_the_tree()
    {
        using var controller = new DemoController(leds: 200, seed: 3);
        var camera = new DemoCamera(controller) { KnowsTurn = false };
        var session = new ScanSession(200, id: 5);
        await using (IScanLink link = await controller.StartScanAsync())
        {
            var scanner = new Scanner(link, camera);
            await scanner.PrepareAsync();
            while (session.Next() is { } turn)
            {
                camera.Turn = turn;
                Assert.True(await session.AddAsync(await scanner.TakeViewAsync()));
                await scanner.ShowFoundAsync(session.Found);
            }
        }

        // A quarter of the way round each time, and no view more than needed.
        Assert.InRange(session.Views.Count, 4, 6);
        MapResult result = session.Result!;
        Assert.DoesNotContain(null, result.Places);
        Assert.InRange(result.Coverage, 0.85, 1);

        await controller.SendMapAsync(result.Map);
        LedMap map = (await controller.GetMapAsync())!;
        Assert.Equal((MapView.AllSides, 5u), (map.View, map.Id));
        float bottom = controller.Tree.Leds.Min(p => p.Y), height = controller.Tree.Leds.Max(p => p.Y) - bottom;
        List<float> errors = [.. map.Leds.ToArray().Select(p =>
            Vector3.Distance(new Vector3(p.X, p.Y, p.Z), (controller.Tree.Leds[p.Index] - new Vector3(0, bottom, 0)) / height)).Order()];
        Assert.InRange(errors[100], 0, 0.015);
        Assert.InRange(errors[180], 0, 0.06);
    }
}
