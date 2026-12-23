namespace CameraTest.Measurement;

/// <summary>One picture as the app received it.</summary>
/// <param name="Time">Time since the start of the measurement.</param>
/// <param name="Brightness">Mean brightness from 0 (black) to 255 (white).</param>
/// <param name="White">The part of <paramref name="Brightness"/> that comes from pixels which are white or nearly white.</param>
public readonly record struct Picture(TimeSpan Time, int Width, int Height, double Brightness, double White)
{
    public const byte NearlyWhite = 230;
}

/// <summary>What the camera reports about one picture. Null means that the phone does not report the value.</summary>
public readonly record struct Reading(TimeSpan Time)
{
    public long? ExposureNs { get; init; }

    public int? Iso { get; init; }

    public bool? AutoFocus { get; init; }

    public float? Focus { get; init; }

    public bool? AutoWhiteBalance { get; init; }

    public float? RedGain { get; init; }

    public float? BlueGain { get; init; }

    /// <summary>The lens in use, on phones that join several lenses into one camera.</summary>
    public string? Lens { get; init; }
}

/// <summary>Everything that the camera delivered in one measurement.</summary>
public sealed record CameraRun(TimeSpan Duration, IReadOnlyList<Picture> Pictures, IReadOnlyList<Reading> Readings)
{
    static readonly TimeSpan Block = TimeSpan.FromSeconds(10);

    public double Rate => Pictures.Count / Duration.TotalSeconds;

    /// <summary>Pictures taken per second. When it is higher than <see cref="Rate"/>, the app was too slow to receive them all.</summary>
    public double CameraRate => Readings.Count / Duration.TotalSeconds;

    public double Brightness => Pictures.Count > 0 ? Pictures.Average(p => p.Brightness) : 0;

    public double White => Pictures.Count > 0 ? Pictures.Average(p => p.White) : 0;

    /// <summary>Pictures per second in the slowest ten seconds, so that a phone that slows down when it gets warm is noticed.</summary>
    public double SlowestRate
    {
        get
        {
            int blocks = Math.Max(1, (int)(Duration / Block));
            if (blocks == 1)
            {
                return Rate;
            }

            var counts = new int[blocks];
            foreach (var picture in Pictures)
            {
                int block = (int)(picture.Time / Block);
                if (block < blocks)
                {
                    counts[block]++;
                }
            }

            return counts.Min() / Block.TotalSeconds;
        }
    }

    /// <summary>The longest time without a new picture, including the time before the first and after the last one.</summary>
    public TimeSpan LongestGap
    {
        get
        {
            var longest = TimeSpan.Zero;
            var previous = TimeSpan.Zero;
            foreach (var time in Pictures.Select(p => p.Time).Append(Duration))
            {
                longest = time - previous > longest ? time - previous : longest;
                previous = time;
            }

            return longest;
        }
    }
}
