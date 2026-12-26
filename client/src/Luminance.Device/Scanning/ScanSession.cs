using Luminance.Core.Imaging;
using Luminance.Core.Mapping;

namespace Luminance.Device.Scanning;

/// <summary>The views of a scan as they come in, the map made from them, and where to take the next one.</summary>
public sealed class ScanSession(int leds, uint? id = null)
{
    /// <summary>Views that are enough for a tree one can walk round.</summary>
    public const int UsualViews = 4;

    private const double Enough = 0.9;          // share of the LEDs that should be found
    private const float WidestGap = 0.3f;       // in turns; opposite sides of the tree share no LEDs

    private readonly uint _id = id ?? (uint)Random.Shared.NextInt64(1, 1L << 32);
    private readonly List<ScannedView> _views = [];

    public int Leds => leds;
    public IReadOnlyList<ScannedView> Views => _views;

    /// <summary>The map from all views so far; null before the first good one.</summary>
    public MapResult? Result { get; private set; }

    /// <summary>The LEDs that at least one view has shown.</summary>
    public IReadOnlySet<int> Found => _views.SelectMany(v => v.Reading.Leds.Keys).ToHashSet();

    /// <summary>
    /// Takes a view into the map. False if it was not kept: it shows too little, or it contradicts the views
    /// before, because the tree was moved or because the two have hardly an LED in common.
    /// </summary>
    public async Task<bool> AddAsync(ScannedView view, CancellationToken cancel = default)
    {
        if (view.Reading.Quality != ViewQuality.Good) return false;
        _views.Add(view);
        try
        {
            await UpdateAsync(cancel).ConfigureAwait(false);
            if (Result!.Places[^1] is not null) return true;
            await RemoveLastAsync(cancel).ConfigureAwait(false);
            return false;
        }
        catch
        {
            _views.RemoveAt(_views.Count - 1);
            throw;
        }
    }

    public async Task RemoveLastAsync(CancellationToken cancel = default)
    {
        if (_views.Count == 0) return;
        _views.RemoveAt(_views.Count - 1);
        await UpdateAsync(cancel).ConfigureAwait(false);
    }

    private async Task UpdateAsync(CancellationToken cancel)
    {
        ScannedView[] views = [.. _views];
        Result = views.Length == 0 ? null : await Task.Run(() => MapBuilder.Build(leds, views, _id), cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Where the next view helps most, in turns round the tree from the first one, 0 to 1; null if the views
    /// are enough. Two neighbouring views must show some LEDs in common: therefore the next view is a
    /// quarter of the way round at most.
    /// </summary>
    public float? Next()
    {
        if (Result is null) return 0f;
        float[] turns = [.. Result.Places.Where(p => p is not null).Select(p => Wrap(p!.Value.Turn)).Order()];
        if (turns.Length == 1) return turns[0] + 0.25f;

        // The widest gap between two neighbours, closed from the side where the walk has arrived.
        (float from, float gap) = turns.Select((t, i) => (t, i + 1 < turns.Length ? turns[i + 1] - t : turns[0] + 1f - t)).MaxBy(g => g.Item2);
        if (gap <= WidestGap && Result.Coverage >= Enough) return null;
        if (gap <= WidestGap) return turns.Length < 2 * UsualViews ? Wrap(from + gap / 2) : null;
        return Wrap(from + (gap < 0.5f ? gap / 2 : 0.25f));
    }

    private static float Wrap(float turn) => turn - MathF.Floor(turn);
}
