using Luminance.Core.Code;

namespace Luminance.Core.Imaging;

/// <summary>
/// Reads one view: finds the spots of light in the 16 pictures of a <see cref="ScanSeries"/> and the
/// LED each of them belongs to.
/// </summary>
public sealed class ViewReader(ScanSeries series)
{
    private const float AtRest = 0.3f;    // pixels: below that the phone counts as not moved
    private const double EnoughReadable = 0.6;

    /// <param name="photos">One for each picture of the series, in its order, all of the same size.</param>
    public ViewReading Read(IReadOnlyList<Photo> photos)
    {
        if (photos.Count != ScanSeries.Pictures) throw new ArgumentException("A view has 16 pictures.", nameof(photos));
        int width = photos[0].Width, height = photos[0].Height;
        if (photos.Any(p => p.Width != width || p.Height != height)) throw new ArgumentException("Pictures of different sizes.", nameof(photos));

        Movement[]? movements = FindMovements(photos);
        if (movements is null) return new ViewReading(width, height, ViewQuality.Shaken, [], [], 0, float.NaN, 0);
        float moved = movements.Max(m => m.Largest(width, height));
        var stack = new PhotoStack(photos, moved < AtRest ? null : movements);

        List<Spot> spots = SpotFinder.Find(stack.Light, stack.Room, width, height);
        spots.Sort((a, b) => b.Brightness.CompareTo(a.Brightness));
        if (spots.Count < Math.Max(6, series.Leds / 20))
            return new ViewReading(width, height, ViewQuality.TooFewSpots, [.. spots.Select(s => new ReadSpot(s, -1))], [], 0, moved, 0);

        var colors = new float[spots.Count][];
        Parallel.For(0, spots.Count, i => colors[i] = stack.ColorsAt(spots[i]));
        SpotColors.Shares[] common = SpotColors.Common([.. colors.Take(SpotColors.SpotsToLearnFrom)]);
        var numbers = new int[spots.Count];
        Parallel.For(0, spots.Count, i =>
        {
            Span<sbyte> symbols = stackalloc sbyte[GolayCode.Length];
            SpotColors.Read(colors[i], common, symbols);
            numbers[i] = GolayCode.Decode(symbols, series.Table);
        });

        // About a quarter of the LEDs hangs free on the side of the viewer. If those cannot be
        // read, something is wrong with the pictures and not with single LEDs.
        int brightest = Math.Clamp(series.Leds / 4, 6, spots.Count);
        double readable = numbers.Take(brightest).Count(n => n >= 0) / (double)brightest;

        // An LED may also be seen a second time, as a reflection. The brighter spot is the LED.
        var leds = new Dictionary<int, Spot>();
        for (int i = 0; i < spots.Count; ++i)
        {
            if (numbers[i] >= 0 && !leds.TryAdd(numbers[i], spots[i])) numbers[i] = -1;
        }
        int before = leds.Count;
        StringCheck.Apply(leds);
        var read = spots.Select((s, i) => new ReadSpot(s, numbers[i] >= 0 && leds.ContainsKey(numbers[i]) ? numbers[i] : -1));
        return new ViewReading(width, height, readable >= EnoughReadable ? ViewQuality.Good : ViewQuality.Unreadable, [.. read], leds,
            readable, moved, before - leds.Count);
    }

    /// <summary>
    /// How every picture lies against one in the middle of the series. The first, dark one has
    /// nothing to hold on to and is not looked at.
    /// </summary>
    private static Movement[]? FindMovements(IReadOnlyList<Photo> photos)
    {
        const int middle = 8;
        var spots = new List<Spot>[photos.Count];
        for (int i = 1; i < photos.Count; ++i) spots[i] = SpotFinder.FindInFrame(photos[i]);
        var movements = new Movement[photos.Count];
        for (int i = 0; i < photos.Count; ++i)
        {
            if (i is 0 or middle || spots[middle].Count < 6 || spots[i].Count < 6)
            {
                movements[i] = Movement.None;    // too few spots is reported later
                continue;
            }
            if (Movement.Between(spots[middle], spots[i]) is not { } movement) return null;
            movements[i] = movement;
        }
        return movements;
    }
}
