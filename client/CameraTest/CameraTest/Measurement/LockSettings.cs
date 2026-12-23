namespace CameraTest.Measurement;

/// <summary>The values that the camera has to keep during the whole test.</summary>
/// <param name="Focus">Focus distance in dioptres (1 / metres), or null for a lens that cannot move.</param>
/// <param name="Daylight">Use the daylight white balance. Otherwise the automatic one is held.</param>
public sealed record LockSettings(long ExposureNs, int Iso, float? Focus, bool Daylight)
{
    // 1/100 s is longer than one dimming cycle of a WS2812 LED, so every picture shows the LED at its true brightness.
    // It is also one full flicker of lamps on 50 Hz mains.
    const long WantedExposureNs = 10_000_000;

    // 2.5 m, about the distance between the phone and the tree.
    const float WantedFocus = 0.4f;

    public static LockSettings For(CameraFacts facts) => new(
        InRange(WantedExposureNs, facts),
        facts.Iso?.Min ?? 100,
        facts.NearestFocus > 0 ? Math.Min(WantedFocus, facts.NearestFocus) : null,
        facts.DaylightPreset);

    /// <summary>The same settings with a quarter of the exposure time, which must make the picture darker.</summary>
    public LockSettings Darker(CameraFacts facts) => this with { ExposureNs = InRange(ExposureNs / 4, facts) };

    static long InRange(long exposureNs, CameraFacts facts) =>
        facts.ExposureNs is var (min, max) ? Math.Clamp(exposureNs, min, max) : exposureNs;
}
