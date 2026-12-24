using System.Diagnostics;
using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;

namespace Luminance.Device.Scanning;

public enum ScanStage
{
    /// <summary>Trying out how bright the LEDs must be.</summary>
    Adjusting,

    /// <summary>Taking the pictures.</summary>
    Pictures,

    /// <summary>Calculating.</summary>
    Reading,
}

/// <param name="Picture">Number of the picture, from 1 to <see cref="ScanSeries.Pictures"/>.</param>
public readonly record struct ScanStep(ScanStage Stage, int Picture);

/// <summary>The camera does not see the LEDs shine.</summary>
public sealed class NoLightException() : Exception("The camera does not see the LEDs.");

/// <summary>
/// Conducts a scan: lets the LEDs show the pictures of the colour code one after another and takes a
/// photo of each.
/// </summary>
/// <remarks>
/// The controller tells when the LEDs really show a picture. The camera needs some time more: a
/// frame that arrives now was taken a moment ago. How long that moment is differs from phone to phone,
/// so it is measured at the beginning.
/// </remarks>
public sealed class Scanner
{
    /// <summary>
    /// The shortest time for one picture. Large areas that change their colour faster than five
    /// times a second can be dangerous for people with photosensitive epilepsy.
    /// </summary>
    public static readonly TimeSpan LeastPerPicture = TimeSpan.FromSeconds(0.2);

    private const int FoundPicture = ScanSeries.Pictures;    // a place behind the pictures of the code
    private const int MostRounds = 6;
    private static readonly TimeSpan LongestDelay = TimeSpan.FromSeconds(1.5);

    private readonly IScanLink _link;
    private readonly IPhotoSource _camera;
    private readonly ViewReader _reader;
    private readonly ScanSeries _series;
    private readonly Photo?[] _photos = new Photo?[ScanSeries.Pictures];
    private readonly float[] _levels;        // of red, green and blue
    private Photo? _dark, _lit;
    private TimeSpan? _delay;

    public Scanner(IScanLink link, IPhotoSource camera)
    {
        _link = link;
        _camera = camera;
        _series = new ScanSeries(link.Leds);
        _reader = new ViewReader(_series);
        // Green looks twice as bright to a camera as the others.
        _levels = [Math.Min(20f, link.Level), Math.Min(12f, link.Level), Math.Min(20f, link.Level)];
    }

    /// <summary>From the moment the LEDs show a picture until the camera delivers it, once it was measured.</summary>
    public TimeSpan? CameraDelay => _delay;

    /// <summary>How bright red, green and blue were in the last view.</summary>
    public IReadOnlyList<int> Levels => [.. _levels.Select(l => (int)MathF.Round(l))];

    /// <summary>The photos of the last view, in the order of the series.</summary>
    public IReadOnlyList<Photo> Photos => [.. _photos.TakeWhile(p => p is not null).Select(p => p!)];

    /// <summary>Loads the pictures into the controller. To be called once before the first view.</summary>
    public async Task PrepareAsync(CancellationToken cancel = default)
    {
        if (_link.Pictures <= ScanSeries.Pictures) throw new ControllerException(ControllerProblem.NotUnderstood, "Too little room for pictures.");
        for (int picture = 0; picture < ScanSeries.Pictures; ++picture)
            await _link.LoadAsync(picture, _series.Bits(picture), cancel).ConfigureAwait(false);
    }

    /// <summary>Photographs the tree from where the phone is now, and reads the numbers of the LEDs.</summary>
    /// <exception cref="NoLightException">No LED is seen even at the highest brightness.</exception>
    public async Task<ScannedView> TakeViewAsync(IProgress<ScanStep>? progress = null, CancellationToken cancel = default)
    {
        progress?.Report(new ScanStep(ScanStage.Adjusting, 0));
        await AdjustAsync(cancel).ConfigureAwait(false);

        var viewpoints = new List<Viewpoint>();
        for (int picture = 0; picture < ScanSeries.Pictures; ++picture)
        {
            progress?.Report(new ScanStep(ScanStage.Pictures, picture + 1));
            _photos[picture] = await TakeAsync(picture, _photos[picture], cancel).ConfigureAwait(false);
            viewpoints.Add(_camera.Viewpoint);
        }

        progress?.Report(new ScanStep(ScanStage.Reading, ScanSeries.Pictures));
        ViewReading reading = await Task.Run(() => _reader.Read([.. _photos.Select(p => p!)]), cancel).ConfigureAwait(false);
        // The result is in the coordinates of a picture in the middle: so the posture at that moment counts.
        return new ScannedView(reading, viewpoints[ScanSeries.Pictures / 2]);
    }

    /// <summary>
    /// Between two views: the LEDs found so far light up green, those that are missing red. So
    /// it can be seen on the tree itself from where the next photos are needed.
    /// </summary>
    public async Task ShowFoundAsync(IReadOnlySet<int> found, CancellationToken cancel = default)
    {
        var bits = new byte[(_series.Leds + 3) / 4];
        for (int led = 0; led < _series.Leds; ++led)
            bits[led >> 2] |= (byte)((int)(found.Contains(led) ? ScanColor.Green : ScanColor.Red) << ((led & 3) * 2));
        await _link.LoadAsync(FoundPicture, bits, cancel).ConfigureAwait(false);
        await _link.ShowAsync(FoundPicture, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Finds a brightness at which the camera sees the colours well: not burnt out, not in the
    /// noise. Every colour gets its own.
    /// </summary>
    private async Task AdjustAsync(CancellationToken cancel)
    {
        await SetLevelsAsync(cancel).ConfigureAwait(false);
        while (_delay is null) await MeasureDelayAsync(cancel).ConfigureAwait(false);

        float[] tooDark = [0f, 0f, 0f], tooBright = [float.MaxValue, float.MaxValue, float.MaxValue];
        bool[] right = new bool[3];
        for (int round = 0; round < MostRounds && right.Contains(false); ++round)
        {
            for (int color = 0; color < 3; ++color)
            {
                if (right[color]) continue;
                _lit = await TakeAsync((int)ScanColor.Red + color, _lit, cancel).ConfigureAwait(false);
                float factor = LightCheck.Correction(_lit, _camera.Viewpoint.Focal), level = _levels[color];
                if (factor > 1f) tooDark[color] = level;
                if (factor < 1f) tooBright[color] = level;
                float next = Math.Clamp(level * factor, 1f, _link.Level);
                // Never back to a level that was tried already.
                if (next >= tooBright[color] || next <= tooDark[color]) next = MathF.Sqrt(Math.Max(tooDark[color], 1f) * Math.Min(tooBright[color], _link.Level));
                right[color] = factor == 1f || MathF.Round(next) == MathF.Round(level);
                _levels[color] = next;
            }
            await SetLevelsAsync(cancel).ConfigureAwait(false);
        }
    }

    private Task SetLevelsAsync(CancellationToken cancel) => _link.SetLevelsAsync(Levels[0], Levels[1], Levels[2], cancel);

    /// <summary>
    /// Switches from darkness to red and watches how long it takes until the light arrives. If
    /// none arrives, the LEDs are made brighter for another attempt.
    /// </summary>
    private async Task MeasureDelayAsync(CancellationToken cancel)
    {
        await _link.ShowAsync((int)ScanColor.Dark, cancel).ConfigureAwait(false);
        await Task.Delay(LongestDelay / 3, cancel).ConfigureAwait(false);
        _dark = await _camera.NextAsync(_dark, cancel).ConfigureAwait(false);

        await _link.ShowAsync((int)ScanColor.Red, cancel).ConfigureAwait(false);
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < LongestDelay)
        {
            _lit = await _camera.NextAsync(_lit, cancel).ConfigureAwait(false);
            if (!LightCheck.Shines(_dark, _lit)) continue;
            // This frame may have been half finished when the light went on; the next one was not.
            TimeSpan first = watch.Elapsed;
            _lit = await _camera.NextAsync(_lit, cancel).ConfigureAwait(false);
            _delay = first + (watch.Elapsed - first) / 2;
            return;
        }
        if (_levels.All(level => level >= _link.Level)) throw new NoLightException();
        for (int color = 0; color < 3; ++color) _levels[color] = Math.Min(_levels[color] * 4f, _link.Level);
        await SetLevelsAsync(cancel).ConfigureAwait(false);
    }

    /// <summary>Shows a picture and takes a photo of it.</summary>
    private async Task<Photo> TakeAsync(int picture, Photo? reuse, CancellationToken cancel)
    {
        await _link.ShowAsync(picture, cancel).ConfigureAwait(false);
        var watch = Stopwatch.StartNew();
        await Task.Delay(_delay!.Value, cancel).ConfigureAwait(false);
        Photo photo = await _camera.NextAsync(reuse, cancel).ConfigureAwait(false);
        if (watch.Elapsed < LeastPerPicture) await Task.Delay(LeastPerPicture - watch.Elapsed, cancel).ConfigureAwait(false);
        return photo;
    }
}
