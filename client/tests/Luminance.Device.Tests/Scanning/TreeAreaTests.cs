using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Device.Demo;
using Luminance.Device.Scanning;

namespace Luminance.Device.Tests.Scanning;

public sealed class TreeAreaTests
{
    [Fact]
    public async Task Only_the_part_with_the_tree_is_kept()
    {
        var large = new CameraSettings { Width = 1080, Height = 1920 };
        using var controller = new DemoController(leds: 150);
        await using IScanLink link = await controller.StartScanAsync();
        var scanner = new Scanner(link, new DemoCamera(controller, large));
        await scanner.PrepareAsync();
        ScannedView view = await scanner.TakeViewAsync();

        Photo photo = scanner.Photos[0];
        Assert.InRange(photo.Width, 500, 900);
        Assert.InRange(photo.Height, 900, 1300);
        Assert.Equal(ViewQuality.Good, view.Reading.Quality);

        // The middle of the lens moves along with the edges, so the spots point in the same directions as before.
        var camera = new VirtualCamera(controller.Tree, turn: 0f, seed: 1, large);
        List<float> away = [.. view.Reading.Leds.Select(l => MathF.Max(
            MathF.Abs(l.Value.X - view.Viewpoint.CentreX!.Value - (camera.PlaceOf(l.Key).X - 540)),
            MathF.Abs(l.Value.Y - view.Viewpoint.CentreY!.Value - (camera.PlaceOf(l.Key).Y - 960)))).Order()];
        Assert.InRange(away.Count, 60, 150);
        Assert.InRange(away[away.Count / 2], 0, 1.5f);
        // The lowest and the highest LED of the tree are inside, with some room round them.
        List<float> rows = [.. controller.Tree.Leds.Select((_, i) => camera.PlaceOf(i).Y - 960 + view.Viewpoint.CentreY!.Value)];
        Assert.InRange(rows.Min(), 30, photo.Height);
        Assert.InRange(rows.Max(), 0, photo.Height - 30);
    }
}
