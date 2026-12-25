using Luminance.Core.Simulation;
using Luminance.Device.Demo;
using Luminance.Device.Scanning;

namespace Luminance.Device.Tests.Scanning;

public sealed class ScannerTests
{
    [Fact]
    public async Task A_camera_that_sees_nothing_is_reported()
    {
        using var controller = new DemoController(leds: 50);
        var camera = new DemoCamera(controller, new CameraSettings { Gain = 0f });
        await using IScanLink link = await controller.StartScanAsync();
        var scanner = new Scanner(link, camera);
        await scanner.PrepareAsync();
        await Assert.ThrowsAsync<NoLightException>(() => scanner.TakeViewAsync());
    }

    [Fact]
    public async Task Found_leds_light_up_green_and_missing_ones_red()
    {
        using var controller = new DemoController(leds: 5);
        await using IScanLink link = await controller.StartScanAsync();
        var scanner = new Scanner(link, new DemoCamera(controller));
        await scanner.PrepareAsync();
        await scanner.ShowFoundAsync(new HashSet<int> { 0, 3 });
        Assert.Equal([20, 12, 20], scanner.Levels);
        Assert.Equal([0, 12, 0, 20, 0, 0, 20, 0, 0, 0, 12, 0, 20, 0, 0], controller.ColorsAt(controller.Now));
    }

    [Fact]
    public async Task A_cancelled_scan_gives_the_tree_back()
    {
        using var controller = new DemoController(leds: 50);
        using var cancel = new CancellationTokenSource();
        await using (IScanLink link = await controller.StartScanAsync())
        {
            var scanner = new Scanner(link, new DemoCamera(controller));
            await scanner.PrepareAsync();
            // Reported on this very thread, so that the end comes in the middle of the pictures.
            var progress = new Immediately(step => { if (step.Picture == 3) cancel.Cancel(); });
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scanner.TakeViewAsync(progress, cancel.Token));
            Assert.Equal("scan", (await controller.GetStatusAsync()).Showing);
        }
        Assert.Equal("none", (await controller.GetStatusAsync()).Showing);
        Assert.NotEqual(0, controller.ColorsAt(controller.Now).Sum(c => c));
    }

    private sealed class Immediately(Action<ScanStep> action) : IProgress<ScanStep>
    {
        public void Report(ScanStep value) => action(value);
    }
}
