using System.Numerics;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Device.Scanning;

namespace Luminance.Lab;

/// <summary>What the scans have in common when their results are written down.</summary>
internal static class Report
{
    public static void View(int number, ScannedView view, string more = "") =>
        Console.WriteLine($"View {number}: {view.Reading.Quality}, {view.Reading.Leds.Count} LEDs in {view.Reading.Spots.Count} spots, "
            + $"{view.Reading.Readable:P0} readable, moved {view.Reading.Movement:0.0} px, {view.Reading.Contradicting} contradicting{more}");

    public static void Map(ScanSession session)
    {
        if (session.Result is not { } result) return;
        LedPosition[] leds = result.Map.Leds.ToArray();
        Console.WriteLine($"Map: {result.Seen} of {leds.Length} LEDs seen ({result.Coverage:P0}), {result.Measured} from two sides, "
            + $"{leds.Count(p => p.Flags.HasFlag(LedFlags.Interpolated))} placed between their neighbours, {leds.Count(p => !p.Known)} unknown, error {result.Error:0.0} px");
        Console.WriteLine($"Cone: radius {result.Map.BaseRadius:0.00} below and {result.Map.TopRadius:0.00} above, in heights of the tree");
        for (int i = 0; i < result.Places.Count; ++i)
        {
            Console.WriteLine(result.Places[i] is { } place
                ? $"View {i + 1} was taken from {place.Turn * 360,4:0}° at a distance of {place.Distance:0.00} heights"
                : $"View {i + 1} does not fit the others and was left out");
        }
    }

    /// <summary>Compares the map with where the LEDs really are. Typical error and that of 90 %, in centimetres.</summary>
    public static (float Typical, float Most) Errors(LedMap map, VirtualTree tree)
    {
        float bottom = tree.Leds.Min(p => p.Y), height = tree.Leds.Max(p => p.Y) - bottom;
        float[] errors = [.. map.Leds.ToArray().Select(p =>
            100f * Vector3.Distance(height * new Vector3(p.X, p.Y, p.Z), tree.Leds[p.Index] - new Vector3(0, bottom, 0))).Order()];
        return (errors[errors.Length / 2], errors[(int)(0.9 * (errors.Length - 1))]);
    }
}
