using System.Diagnostics;
using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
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

public sealed class MistakenLightTests
{
    /// <summary>Somebody opens the door to a bright room just before the LEDs of the first view light up.</summary>
    private sealed class DazzledCamera(IPhotoSource inner) : IPhotoSource
    {
        private int _frames;
        private CameraFrame _dazzled;
        public Viewpoint Viewpoint => inner.Viewpoint;

        public async Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel)
        {
            // The frame after the bright one is there already too, however slow this computer is.
            if (++_frames == 3) return _dazzled with { Taken = _dazzled.Taken + TimeSpan.FromSeconds(1 / 30.0) };
            CameraFrame frame = await inner.NextAsync(from, reuse, cancel);
            if (_frames != 2) return frame;
            frame.Photo.Rgb.AsSpan(0, frame.Photo.Rgb.Length / 10).Fill(240);
            return _dazzled = frame;
        }
    }

    [Fact]
    public async Task Only_the_view_in_which_it_happens_is_lost()
    {
        using var controller = new DemoController(leds: 60);
        await using IScanLink link = await controller.StartScanAsync();
        // Its frames arrive late, so the LEDs are still dark in several of them when they shine already.
        var scanner = new Scanner(link, new DazzledCamera(new DemoCamera(controller) { Delay = TimeSpan.FromMilliseconds(250) }));
        await scanner.PrepareAsync();
        Assert.NotEqual(ViewQuality.Good, (await scanner.TakeViewAsync()).Reading.Quality);
        Assert.Equal(ViewQuality.Good, (await scanner.TakeViewAsync()).Reading.Quality);
    }
}

public sealed class TremblingHandTests
{
    [Fact]
    public async Task Lamps_that_move_in_the_picture_are_not_mistaken_for_the_leds()
    {
        using var controller = new DemoController(leds: 100);
        await using IScanLink link = await controller.StartScanAsync();
        var camera = new DemoCamera(controller, new CameraSettings { Shake = 3f, Room = 0.02f }) { Delay = TimeSpan.FromMilliseconds(250) };
        var scanner = new Scanner(link, camera);
        await scanner.PrepareAsync();
        Assert.Equal(ViewQuality.Good, (await scanner.TakeViewAsync()).Reading.Quality);
    }
}

public sealed class SafetyTests
{
    /// <summary>Notes how long a picture had been on the LEDs when the next change was ordered.</summary>
    private sealed class WatchedLink(IScanLink inner) : IScanLink
    {
        private readonly Stopwatch _shown = new();
        private (int, int, int) _levels;
        public List<TimeSpan> Lasted { get; } = [];
        public int Leds => inner.Leds;
        public int Pictures => inner.Pictures;
        public int Level => inner.Level;
        public Task LoadAsync(int picture, byte[] bits, CancellationToken cancel) => inner.LoadAsync(picture, bits, cancel);

        public Task SetLevelsAsync(int red, int green, int blue, CancellationToken cancel)
        {
            if (_levels != (red, green, blue)) Note();
            _levels = (red, green, blue);
            return inner.SetLevelsAsync(red, green, blue, cancel);
        }

        public async Task<TimeSpan> ShowAsync(int picture, CancellationToken cancel)
        {
            Note();
            TimeSpan since = await inner.ShowAsync(picture, cancel);
            _shown.Restart();
            return since;
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();

        private void Note()
        {
            if (_shown.IsRunning) Lasted.Add(_shown.Elapsed);
        }
    }

    [Fact]
    public async Task The_lights_never_change_faster_than_five_times_a_second()
    {
        using var controller = new DemoController(leds: 60);
        await using var link = new WatchedLink(await controller.StartScanAsync());
        // The faster the phone, the less there is to wait for.
        var scanner = new Scanner(link, new DemoCamera(controller) { Delay = TimeSpan.FromMilliseconds(40) });
        await scanner.PrepareAsync();
        await scanner.HoldAsync();
        var found = new HashSet<int>();
        for (int view = 0; view < 2; ++view)    // from the second one on the clocks are known, and little is waited for
        {
            await scanner.ShowFoundAsync(found);
            found.UnionWith((await scanner.TakeViewAsync()).Reading.Leds.Keys);
        }
        await scanner.ShowFoundAsync(found);

        Assert.True(link.Lasted.Count > 2 * ScanSeries.Pictures);
        // A timer of the computer may end a few thousandths early.
        Assert.All(link.Lasted, time => Assert.True(time > Scanner.LeastPerPicture - TimeSpan.FromMilliseconds(5), $"{time.TotalMilliseconds:F0} ms"));
    }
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
