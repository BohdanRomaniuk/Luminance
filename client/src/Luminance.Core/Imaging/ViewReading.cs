namespace Luminance.Core.Imaging;

/// <summary>A spot of light together with the LED it belongs to.</summary>
/// <param name="Led">Number of the LED, or -1 if the colours of the spot give none.</param>
public readonly record struct ReadSpot(Spot Spot, int Led);

/// <summary>What can be said about one view of the tree.</summary>
public enum ViewQuality
{
    Good,

    /// <summary>Hardly any light found: LEDs too dark, not connected, or the phone looks elsewhere.</summary>
    TooFewSpots,

    /// <summary>
    /// Spots found, but their colours make no sense: the phone or the lamps of the room have
    /// moved, or something else than this tree shines.
    /// </summary>
    Unreadable,

    /// <summary>The phone has moved too much to bring the pictures into line.</summary>
    Shaken,
}

/// <summary>The result of one view: where in the picture which LED was seen.</summary>
public sealed class ViewReading
{
    private readonly Dictionary<int, Spot> _leds;

    internal ViewReading(int width, int height, ViewQuality quality, IReadOnlyList<ReadSpot> spots, Dictionary<int, Spot> leds,
        double readable, float movement, int contradicting)
    {
        Width = width;
        Height = height;
        Quality = quality;
        Spots = spots;
        _leds = leds;
        Readable = readable;
        Movement = movement;
        Contradicting = contradicting;
    }

    public int Width { get; }
    public int Height { get; }
    public ViewQuality Quality { get; }

    /// <summary>Everything that shone, the brightest first; also reflections and spots without a number.</summary>
    public IReadOnlyList<ReadSpot> Spots { get; }

    /// <summary>The LEDs that were recognised.</summary>
    public IReadOnlyDictionary<int, Spot> Leds => _leds;

    /// <summary>Share of the brightest spots that gave a number.</summary>
    public double Readable { get; }

    /// <summary>How far the phone has moved between the pictures, in pixels.</summary>
    public float Movement { get; }

    /// <summary>Numbers dropped because their neighbours on the string are somewhere else.</summary>
    public int Contradicting { get; }
}
