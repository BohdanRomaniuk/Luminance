using System.Diagnostics;

namespace CameraTest.Measurement;

/// <summary>Collects pictures and readings, which arrive on two different camera threads.</summary>
public sealed class Recorder
{
    readonly Lock gate = new();
    readonly List<Picture> pictures = [];
    readonly List<Reading> readings = [];
    long start = Stopwatch.GetTimestamp();

    public void AddPicture(int width, int height, double brightness, double white)
    {
        lock (gate)
        {
            pictures.Add(new Picture(Stopwatch.GetElapsedTime(start), width, height, brightness, white));
        }
    }

    public void AddReading(Reading reading)
    {
        lock (gate)
        {
            readings.Add(reading with { Time = Stopwatch.GetElapsedTime(start) });
        }
    }

    /// <summary>Forgets everything so far, so that the time in which the camera starts and settles does not count.</summary>
    public void Restart()
    {
        lock (gate)
        {
            pictures.Clear();
            readings.Clear();
            start = Stopwatch.GetTimestamp();
        }
    }

    /// <summary>What has been collected since the last <see cref="Restart"/>.</summary>
    public CameraRun Snapshot()
    {
        lock (gate)
        {
            return new CameraRun(Stopwatch.GetElapsedTime(start), [.. pictures], [.. readings]);
        }
    }
}
