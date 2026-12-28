using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Device.Demo;
using Luminance.Device.Scanning;

namespace Luminance.Device.Tests.Scanning;

public sealed class LightLevelTests
{
    [Theory]
    [InlineData(1.5f, 40, 255)]     // a camera that sees little: far away, or a dark lens
    [InlineData(51f, 6, 60)]
    [InlineData(1500f, 1, 8)]       // a very sensitive one
    public async Task The_leds_shine_as_brightly_as_the_camera_needs(float gain, int lowest, int highest)
    {
        using var controller = new DemoController(leds: 150);
        var camera = new DemoCamera(controller, new CameraSettings { Gain = gain });
        await using IScanLink link = await controller.StartScanAsync();
        var scanner = new Scanner(link, camera);
        await scanner.PrepareAsync();
        ScannedView view = await scanner.TakeViewAsync();

        Assert.Equal(ViewQuality.Good, view.Reading.Quality);
        Assert.All(scanner.Levels, level => Assert.InRange(level, lowest, highest));
    }
}
