using System.Diagnostics;
using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Device.Demo;
using Luminance.Device.Scanning;

namespace Luminance.Device.Tests.Scanning;

public sealed class CameraDelayTests
{
    [Theory]
    [InlineData(40)]
    [InlineData(250)]
    public async Task The_delay_of_the_camera_is_measured(int milliseconds)
    {
        using var controller = new DemoController(leds: 100);
        var camera = new DemoCamera(controller) { Delay = TimeSpan.FromMilliseconds(milliseconds) };
        await using IScanLink link = await controller.StartScanAsync();
        var scanner = new Scanner(link, camera);
        await scanner.PrepareAsync();
        var watch = Stopwatch.StartNew();
        ScannedView view = await scanner.TakeViewAsync();

        Assert.Equal(ViewQuality.Good, view.Reading.Quality);
        // Up to two frames are added to be sure, and here the time for painting the photo.
        Assert.InRange(scanner.CameraDelay!.Value.TotalMilliseconds, milliseconds, milliseconds + 400);
        // Never faster than five pictures a second: that could be dangerous for some people.
        Assert.True(watch.Elapsed > ScanSeries.Pictures * Scanner.LeastPerPicture);
    }
}
