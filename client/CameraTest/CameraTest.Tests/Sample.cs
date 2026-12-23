using CameraTest.Measurement;

namespace CameraTest.Tests;

/// <summary>A phone and a test run in which everything is right. Each test changes the one thing it is about.</summary>
static class Sample
{
    public static readonly CameraFacts Phone = new()
    {
        CameraId = "0",
        HardwareLevel = "Full",
        ManualSensor = true,
        ExposureNs = (20_000, 500_000_000),
        Iso = (50, 3200),
        DaylightPreset = true,
        NearestFocus = 10,
        FocusScale = "Calibrated",
        MaxRate = 60,
    };

    public static readonly LockSettings Asked = LockSettings.For(Phone);

    public static readonly CameraRun Darker = Run(seconds: 5, brightness: 45);

    public static CameraRun Run(double seconds = 60, double rate = 30, double brightness = 85, int width = 1920, int height = 1080, Func<int, Reading, Reading>? change = null)
    {
        var good = new Reading
        {
            ExposureNs = Asked.ExposureNs,
            Iso = Asked.Iso,
            AutoFocus = false,
            Focus = Asked.Focus,
            AutoWhiteBalance = false,
            RedGain = 1.9f,
            BlueGain = 1.6f,
        };
        var times = Enumerable.Range(0, (int)(seconds * rate)).Select(i => TimeSpan.FromSeconds(i / rate)).ToList();
        return new CameraRun(
            TimeSpan.FromSeconds(seconds),
            [.. times.Select(t => new Picture(t, width, height, brightness, brightness >= Picture.NearlyWhite ? brightness : 0))],
            [.. times.Select((t, i) => (change?.Invoke(i, good) ?? good) with { Time = t })]);
    }

    /// <summary>A run in which the first half of the readings differs from the second half.</summary>
    public static CameraRun RunThatChanges(Func<Reading, Reading> change) => Run(change: (i, r) => i < 900 ? r : change(r));

    public static CameraRun RunWith(Func<Reading, Reading> change) => Run(change: (_, r) => change(r));
}
