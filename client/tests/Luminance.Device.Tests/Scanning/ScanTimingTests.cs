using System.Diagnostics;
using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Device.Demo;
using Luminance.Device.Scanning;

namespace Luminance.Device.Tests.Scanning;

/// <summary>Every photo must show the picture it belongs to, whatever happens on the way.</summary>
public abstract class ScanTimingTests
{
    /// <summary>A Wi-Fi that needs now and then much longer than usual, to the controller and back.</summary>
    private sealed class SlowLink(IScanLink inner, int most) : IScanLink
    {
        private readonly Random _random = new(2);
        public int Leds => inner.Leds;
        public int Pictures => inner.Pictures;
        public int Level => inner.Level;
        public Task SetLevelsAsync(int red, int green, int blue, CancellationToken cancel) => inner.SetLevelsAsync(red, green, blue, cancel);
        public Task LoadAsync(int picture, byte[] bits, CancellationToken cancel) => inner.LoadAsync(picture, bits, cancel);

        public async Task<TimeSpan> ShowAsync(int picture, CancellationToken cancel)
        {
            await Task.Delay(_random.Next(most), cancel);
            TimeSpan since = await inner.ShowAsync(picture, cancel);
            await Task.Delay(_random.Next(most), cancel);
            return since;
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    /// <param name="delay">Of the camera, in milliseconds.</param>
    /// <param name="hiccups">How much later a frame may arrive now and then.</param>
    /// <param name="wifi">The longest time to the controller, and the longest back.</param>
    protected static async Task CheckAsync(int delay, int hiccups, int wifi)
    {
        using var controller = new DemoController(leds: 100);
        var camera = new DemoCamera(controller) { Delay = TimeSpan.FromMilliseconds(delay), Hiccups = TimeSpan.FromMilliseconds(hiccups) };
        await using IScanLink link = new SlowLink(await controller.StartScanAsync(), wifi);
        var scanner = new Scanner(link, camera);
        await scanner.PrepareAsync();
        var watch = Stopwatch.StartNew();
        ScannedView view = await scanner.TakeViewAsync();

        Assert.Equal(ViewQuality.Good, view.Reading.Quality);
        Assert.InRange(view.Reading.Leds.Count, 45, 100);
        // Never faster than five pictures a second: that could be dangerous for some people.
        Assert.True(watch.Elapsed > ScanSeries.Pictures * Scanner.LeastPerPicture);
    }
}

// In classes of their own, because the tests of a class run one after another.

public sealed class CameraDelayTests : ScanTimingTests
{
    [Theory]
    [InlineData(40)]
    [InlineData(250)]
    public Task The_delay_of_the_camera_does_not_matter(int delay) => CheckAsync(delay, hiccups: 0, wifi: 1);
}

public sealed class BusyPhoneTests : ScanTimingTests
{
    [Fact]
    public Task Frames_that_arrive_late_do_no_harm() => CheckAsync(60, hiccups: 400, wifi: 1);
}

public sealed class BusyNetworkTests : ScanTimingTests
{
    [Fact]
    public Task Answers_that_arrive_late_do_no_harm() => CheckAsync(90, hiccups: 100, wifi: 250);
}

public sealed class StoppedCameraTests
{
    /// <summary>A camera that stops after some frames.</summary>
    private sealed class DyingCamera(IPhotoSource inner, int frames) : IPhotoSource
    {
        private int _left = frames;
        public Viewpoint Viewpoint => inner.Viewpoint;

        public async Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel)
        {
            if (--_left < 0) await Task.Delay(Timeout.Infinite, cancel);
            return await inner.NextAsync(from, reuse, cancel);
        }
    }

    [Fact]
    public async Task A_camera_that_has_stopped_is_reported()
    {
        using var controller = new DemoController(leds: 30);
        await using IScanLink link = await controller.StartScanAsync();
        var scanner = new Scanner(link, new DyingCamera(new DemoCamera(controller), 8));
        await scanner.PrepareAsync();
        await Assert.ThrowsAsync<NoPhotoException>(() => scanner.TakeViewAsync());
    }
}
