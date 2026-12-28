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

/// <summary>The camera has stopped to deliver pictures.</summary>
public sealed class NoPhotoException() : Exception("The camera delivers no pictures.");

/// <summary>
/// Conducts a scan: lets the LEDs show the pictures of the colour code one after another and takes a
/// photo of each.
/// </summary>
/// <remarks>
/// A frame that arrives now was taken a moment ago, and how long that moment is changes from phone to phone
/// and from frame to frame. So nothing is said about delays here: the controller tells since when the LEDs show a
/// picture, the camera when it has taken a frame, and how the two clocks belong together is found out at the
/// beginning of every view.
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
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(0.5), LongestDelay = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Moment = TimeSpan.FromTicks(1);

    private readonly IScanLink _link;
    private readonly IPhotoSource _camera;
    private readonly ViewReader _reader;
    private readonly ScanSeries _series;
    private readonly Photo?[] _photos = new Photo?[ScanSeries.Pictures];
    private readonly float[] _levels;        // of red, green and blue
    private readonly Stopwatch _shown = Stopwatch.StartNew();    // since the LEDs show what they show now
    private Photo? _dark, _lit, _whole;

    // Added to a time of the controller, gives the time of the camera from which on frames are good: as far as
    // this view knows, and as it has proved true, because the photos of a view could be read.
    private TimeSpan? _offset, _proven;

    public Scanner(IScanLink link, IPhotoSource camera)
    {
        _link = link;
        _camera = camera;
        _series = new ScanSeries(link.Leds);
        _reader = new ViewReader(_series);
        // Green looks twice as bright to a camera as the others.
        _levels = [Math.Min(20f, link.Level), Math.Min(12f, link.Level), Math.Min(20f, link.Level)];
    }

    /// <summary>How bright red, green and blue were in the last view.</summary>
    public IReadOnlyList<int> Levels => [.. _levels.Select(l => (int)MathF.Round(l))];

    /// <summary>The photos of the last view, in the order of the series, cut to the tree.</summary>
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
    /// <exception cref="NoPhotoException">The camera has stopped.</exception>
    public async Task<ScannedView> TakeViewAsync(IProgress<ScanStep>? progress = null, CancellationToken cancel = default)
    {
        progress?.Report(new ScanStep(ScanStage.Adjusting, 0));
        _offset = _proven;
        PhotoArea area = await AdjustAsync(cancel).ConfigureAwait(false);

        var viewpoints = new List<Viewpoint>();
        for (int picture = 0; picture < ScanSeries.Pictures; ++picture)
        {
            progress?.Report(new ScanStep(ScanStage.Pictures, picture + 1));
            _whole = await TakeAsync(picture, _whole, cancel).ConfigureAwait(false);
            _photos[picture] = _whole.Cut(area, _photos[picture]);
            viewpoints.Add(_camera.Viewpoint);
        }

        progress?.Report(new ScanStep(ScanStage.Reading, ScanSeries.Pictures));
        ViewReading reading = await Task.Run(() => _reader.Read([.. _photos.Select(p => p!)]), cancel).ConfigureAwait(false);
        if (reading.Quality == ViewQuality.Good) _proven = _offset;
        // The result is in the coordinates of a picture in the middle: so the posture at that moment counts.
        Viewpoint viewpoint = viewpoints[ScanSeries.Pictures / 2];
        return new ScannedView(reading, viewpoint with
        {
            CentreX = (viewpoint.CentreX ?? _whole!.Width / 2f) - area.X,
            CentreY = (viewpoint.CentreY ?? _whole!.Height / 2f) - area.Y,
        });
    }

    /// <summary>
    /// To be called at least every half minute while no view is taken: otherwise the controller believes that
    /// the phone has gone away, and shows its effect again.
    /// </summary>
    public Task HoldAsync(CancellationToken cancel = default) => SendLevelsAsync(cancel);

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
        await ShowAsync(FoundPicture, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Finds a brightness at which the camera sees the colours well: not burnt out, not in the
    /// noise. Every colour gets its own.
    /// </summary>
    /// <returns>The part of the photos with the tree.</returns>
    private async Task<PhotoArea> AdjustAsync(CancellationToken cancel)
    {
        await CompareClocksAsync(cancel).ConfigureAwait(false);

        bool isRed = true;    // the photo that is there already
        float[] tooDark = [0f, 0f, 0f], tooBright = [float.MaxValue, float.MaxValue, float.MaxValue];
        bool[] right = new bool[3];
        for (int round = 0; round < MostRounds && right.Contains(false); ++round)
        {
            for (int color = 0; color < 3; ++color)
            {
                if (right[color]) continue;
                if (!isRed) _lit = await TakeAsync((int)ScanColor.Red + color, _lit, cancel).ConfigureAwait(false);
                isRed = false;
                float factor = LightCheck.Correction(_lit!, _camera.Viewpoint.Focal), level = _levels[color];
                if (factor > 1f) tooDark[color] = level;
                if (factor < 1f) tooBright[color] = level;
                float next = Math.Clamp(level * factor, 1f, _link.Level);
                // Never back to a level that was tried already.
                if (next >= tooBright[color] || next <= tooDark[color]) next = MathF.Sqrt(Math.Max(tooDark[color], 1f) * Math.Min(tooBright[color], _link.Level));
                right[color] = factor == 1f || MathF.Round(next) == MathF.Round(level);
                _levels[color] = next;
            }
        }
        return LightCheck.AreaOfTree(_dark!, _lit!);
    }

    private Task SendLevelsAsync(CancellationToken cancel) => _link.SetLevelsAsync(Levels[0], Levels[1], Levels[2], cancel);

    /// <summary>
    /// Shows a picture, but not before the LEDs have shown the last one for <see cref="LeastPerPicture"/>. Every change
    /// passes through here, that of the brightness too: it arrives together with the next picture.
    /// </summary>
    /// <returns>Since when the LEDs show the picture, by the clock of the controller.</returns>
    private async Task<TimeSpan> ShowAsync(int picture, CancellationToken cancel)
    {
        TimeSpan left = LeastPerPicture - _shown.Elapsed;
        if (left > TimeSpan.Zero) await Task.Delay(left, cancel).ConfigureAwait(false);
        await SendLevelsAsync(cancel).ConfigureAwait(false);
        TimeSpan since = await _link.ShowAsync(picture, cancel).ConfigureAwait(false);
        _shown.Restart();
        return since;
    }

    /// <summary>
    /// Switches from darkness to red and watches in which frame the light arrives. If it arrives in none, the LEDs
    /// are made brighter for another attempt. Leaves a dark and a red photo behind.
    /// </summary>
    private async Task CompareClocksAsync(CancellationToken cancel)
    {
        while (true)
        {
            TimeSpan since = await ShowAsync((int)ScanColor.Dark, cancel).ConfigureAwait(false);
            if (_offset is null) await Task.Delay(Settling, cancel).ConfigureAwait(false);
            CameraFrame frame = await NextAsync(_offset is { } known ? since + known : TimeSpan.MinValue, _dark, cancel).ConfigureAwait(false);
            _dark = frame.Photo;

            since = await ShowAsync((int)ScanColor.Red, cancel).ConfigureAwait(false);
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < LongestDelay)
            {
                frame = await NextAsync(frame.Taken + Moment, _lit, cancel).ConfigureAwait(false);
                _lit = frame.Photo;
                if (!LightCheck.Shines(_dark, _lit)) continue;
                // This frame may have been half finished when the light went on; the next one was not.
                frame = await NextAsync(frame.Taken + Moment, _lit, cancel).ConfigureAwait(false);
                _lit = frame.Photo;
                // If the phone has missed frames, this is later than necessary, but not too early. So the least of all views is
                // the best. Only if something else than the LEDs has lit up is it too early, and then the view fails.
                TimeSpan offset = frame.Taken - since;
                if (_offset is null || offset < _offset) _offset = offset;
                return;
            }
            if (_levels.All(level => level >= _link.Level)) throw new NoLightException();
            for (int color = 0; color < 3; ++color) _levels[color] = Math.Min(_levels[color] * 4f, _link.Level);
        }
    }

    /// <summary>Shows a picture and takes a photo of it.</summary>
    private async Task<Photo> TakeAsync(int picture, Photo? reuse, CancellationToken cancel)
    {
        TimeSpan since = await ShowAsync(picture, cancel).ConfigureAwait(false);
        return (await NextAsync(since + _offset!.Value, reuse, cancel).ConfigureAwait(false)).Photo;
    }

    private async Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Patience);
        try
        {
            return await _camera.NextAsync(from, reuse, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            _offset = _proven = null;    // the clock of the camera may have begun anew
            throw new NoPhotoException();
        }
    }
}
