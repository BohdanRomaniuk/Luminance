using System.Diagnostics;
using System.Numerics;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Device;
using Luminance.Device.Scanning;

namespace Luminance.Lab;

/// <summary>
/// The camera of a phone in front of a simulated tree whose LEDs are driven by a real controller:
/// every photo shows what the controller says its LEDs show.
/// </summary>
internal sealed class LiveCamera(IController controller, VirtualTree tree) : IPhotoSource
{
    private static readonly CameraSettings Settings = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private VirtualCamera _camera = new(tree, 0f, 1, Settings);

    public Viewpoint Viewpoint => new(Settings.Focal) { Up = _camera.Up };

    public void GoTo(float turn) => _camera = new VirtualCamera(tree, turn, 1 + (int)(1000 * turn), Settings);

    /// <summary>How far a spot is from the LED it is said to be, in pixels.</summary>
    /// <param name="view">Its photos were cut to the tree; how much is missing shows in where their middle is now.</param>
    public float Distance(int led, Spot spot, Viewpoint view)
    {
        var missing = new Vector2(Settings.Width / 2f - view.CentreX!.Value, Settings.Height / 2f - view.CentreY!.Value);
        return Vector2.Distance(_camera.PlaceOf(led) - missing, new Vector2(spot.X, spot.Y));
    }

    public async Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel)
    {
        if (from > _clock.Elapsed) await Task.Delay(from - _clock.Elapsed, cancel);
        TimeSpan taken = _clock.Elapsed;    // the colours that arrive are not older
        byte[] colors = await controller.GetLiveAsync(cancel);
        if (colors.Length != 3 * tree.Leds.Count) throw new InvalidDataException("The controller has another number of LEDs than before.");
        Photo photo = reuse ?? new Photo(Settings.Width, Settings.Height);
        _camera.Take(colors, photo);
        return new CameraFrame(photo, taken);
    }
}
