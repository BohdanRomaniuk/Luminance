using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Device.Scanning;

namespace Luminance.Device.Demo;

/// <summary>The camera of a phone in front of the tree of a <see cref="DemoController"/>.</summary>
public sealed class DemoCamera : IPhotoSource
{
    private static readonly TimeSpan Frame = TimeSpan.FromSeconds(1 / 30.0);
    private static readonly TimeSpan Epoch = TimeSpan.FromHours(77);    // its clock has nothing to do with that of the controller

    private readonly DemoController _controller;
    private readonly Random _random = new(1);
    private readonly CameraSettings _settings;
    private readonly SemaphoreSlim _turnstile = new(1, 1);
    private VirtualCamera? _camera;
    private (VirtualTree? Tree, float Turn) _made;

    public DemoCamera(DemoController controller, CameraSettings? settings = null)
    {
        _controller = controller;
        _settings = settings ?? new CameraSettings();
    }

    /// <summary>Where the phone stands, in turns round the tree: 0 in front, 0.25 on the right.</summary>
    public float Turn { get; set; }

    /// <summary>From the light on the sensor to the delivery of the frame.</summary>
    public TimeSpan Delay { get; init; } = TimeSpan.FromMilliseconds(90);

    /// <summary>How much longer that may take now and then, when the phone is busy.</summary>
    public TimeSpan Hiccups { get; init; }

    /// <summary>Whether the application is told how far the phone has gone round the tree.</summary>
    public bool KnowsTurn { get; init; } = true;

    public Viewpoint Viewpoint => new(_settings.Focal) { Up = _camera?.Up, Turn = KnowsTurn ? Turn : null };

    public async Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel)
    {
        await _turnstile.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            TimeSpan delay = Delay + _random.NextDouble() * Hiccups, earliest = _controller.Now - delay;
            if (from > earliest + Epoch) earliest = from - Epoch;
            TimeSpan taken = Math.Ceiling(earliest / Frame) * Frame, wait = taken + delay - _controller.Now;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, cancel).ConfigureAwait(false);
            byte[] colors = _controller.ColorsAt(taken);
            return new CameraFrame(await Task.Run(() => Take(colors, reuse), cancel).ConfigureAwait(false), taken + Epoch);
        }
        finally
        {
            _turnstile.Release();
        }
    }

    private Photo Take(byte[] colors, Photo? reuse)
    {
        (VirtualTree Tree, float Turn) wanted = (_controller.Tree, Turn);
        if (_camera is null || _made != wanted)
        {
            _camera = new VirtualCamera(wanted.Tree, wanted.Turn, seed: 1 + (int)(1000 * wanted.Turn), _settings);
            _made = wanted;
        }
        Photo photo = reuse is not null && reuse.Width == _settings.Width && reuse.Height == _settings.Height ? reuse : new Photo(_settings.Width, _settings.Height);
        if (colors.Length == 3 * wanted.Tree.Leds.Count) _camera.Take(colors, photo);
        return photo;
    }
}
