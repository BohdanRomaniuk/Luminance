namespace CameraTest.Measurement;

/// <summary>The text that the user sends back. It grows step by step, so it is useful even when the test breaks off.</summary>
public sealed class Report
{
    readonly List<string> lines = [];

    public void Add(string line) => lines.Add(line);

    public void Add(CameraFacts facts)
    {
        lines.Add($"Camera: {facts.CameraId}, hardware level {facts.HardwareLevel}, manual sensor {(facts.ManualSensor ? "yes" : "no")}");
        lines.Add($"Exposure range: {(facts.ExposureNs is var (shortest, longest) ? $"{Text.Exposure(shortest)} to {Text.Exposure(longest)}" : "not reported")}");
        lines.Add($"ISO range: {(facts.Iso is var (lowest, highest) ? $"{lowest} to {highest}" : "not reported")}");
        lines.Add($"White balance: {(facts.DaylightPreset ? "daylight preset" : "no daylight preset")}");
        lines.Add($"Focus: {(facts.NearestFocus > 0 ? $"from {Text.Distance(facts.NearestFocus)}, scale {facts.FocusScale}" : "fixed")}");
        lines.Add($"1080p pictures: {(facts.MaxRate is { } rate ? $"up to {rate:0} per second" : "not offered")}");
    }

    public void Add(LockSettings asked) => lines.Add(
        $"Asked for: {Text.Exposure(asked.ExposureNs)}, ISO {asked.Iso}, white balance {(asked.Daylight ? "daylight" : "held")}, " +
        $"focus {(asked.Focus is { } focus ? Text.Distance(focus) : "fixed")}");

    public void Add(LockSettings used, CameraRun run) => lines.Add(
        $"With {Text.Exposure(used.ExposureNs)}: {run.Duration.TotalSeconds:0} s, {run.Pictures.Count} pictures received, " +
        $"{run.Readings.Count} taken by the camera, longest gap {run.LongestGap.TotalMilliseconds:0} ms" +
        (run.Pictures.Count > 0 ? $", brightness {run.Pictures.Min(p => p.Brightness):0} to {run.Pictures.Max(p => p.Brightness):0} of 255" : ""));

    public void Add(Verdict verdict)
    {
        lines.Add($"Result: {verdict.Headline}");
        lines.AddRange(verdict.Checks.Select(c => $"{c.Symbol} {c.Name}: {c.Detail}"));
    }

    public override string ToString() => string.Join('\n', lines);
}
