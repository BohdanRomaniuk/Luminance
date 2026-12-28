using System.Diagnostics;
using Luminance.Core.Effects;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Device;
using Luminance.Device.Scanning;

namespace Luminance.Lab;

/// <summary>
/// The whole way: scan, map, upload, and the band of light that must climb the tree evenly. Since
/// the tree is simulated, it is known where every LED really is.
/// </summary>
internal static class TrialScan
{
    public static async Task<bool> RunAsync(IController controller, int views, string? folder)
    {
        ControllerStatus status = await controller.GetStatusAsync();
        Console.WriteLine($"{status.Name} at {controller.Address}, firmware {status.Version}, {status.Leds} LEDs");
        VirtualTree tree = VirtualTree.Create(status.Leds, seed: 7);
        var camera = new LiveCamera(controller, tree);
        var session = new ScanSession(status.Leds);
        ScanRecord? record = folder is null ? null : ScanRecord.Create(folder, status.Leds, $"Simulated tree, firmware {status.Version}");
        bool good = true;

        await using (IScanLink link = await controller.StartScanAsync())
        {
            var scanner = new Scanner(link, camera);
            await scanner.PrepareAsync();
            for (int i = 0; i < views; ++i)
            {
                camera.GoTo(i / (float)views);
                var watch = Stopwatch.StartNew();
                ScannedView view = await scanner.TakeViewAsync();
                int wrong = view.Reading.Leds.Count(l => camera.Distance(l.Key, l.Value, view.Viewpoint) > 20f);
                Report.View($"View {i + 1}", view, $", {wrong} more than 20 px away; {watch.Elapsed.TotalSeconds:0.0} s, "
                    + $"levels {string.Join('/', scanner.Levels)} of {link.Level}");
                bool used = await session.AddAsync(view);
                if (used) record?.Add(scanner.Photos, view.Viewpoint, scanner.Levels);
                else record?.AddRefused(scanner.Photos, view.Viewpoint, scanner.Levels);
                good &= used;
                await scanner.ShowFoundAsync(session.Found);
            }
        }
        if (session.Result is not { } result) return false;
        Report.Map(session);
        (float typical, float most) = Report.Errors(result.Map, tree);
        Console.WriteLine($"Compared with the real places: typically {typical:0.0} cm, 90 % below {most:0.0} cm, on a tree of {100 * tree.Height:0} cm");
        // If the lowest LED of all was not seen, the whole map stands some centimetres too high. No effect shows that.
        good &= views < 4 || typical < 3f && most < 8f;

        await controller.SendMapAsync(result.Map);
        LedMap? stored = await controller.GetMapAsync();
        status = await controller.GetStatusAsync();
        good &= Check("The controller has stored the map", stored is not null && stored.ToFile().AsSpan().SequenceEqual(result.Map.ToFile()));
        good &= Check("... and works with it", status.LayoutId == result.Map.Id && status.LayoutDims == result.Map.View);
        good &= await WatchBandAsync(controller, tree);
        return good;
    }

    private static bool Check(string what, bool good)
    {
        Console.WriteLine($"{(good ? "ok  " : "BAD ")} {what}");
        return good;
    }

    /// <summary>
    /// The band of light climbs for five seconds and then goes round the tree. Both must be true for the real places
    /// of the LEDs that shine, not only for those in the map.
    /// </summary>
    private static async Task<bool> WatchBandAsync(IController controller, VirtualTree tree)
    {
        float bottom = tree.Leds.Min(p => p.Y), height = tree.Leds.Max(p => p.Y) - bottom;
        await controller.ShowTestAsync(TestPicture.Band, seconds: (int)TestBand.Seconds);
        var watch = Stopwatch.StartNew();
        List<(double Time, double Height, double Spread)> climbing = [];
        List<(double Time, double Turn)> turning = [];
        while (watch.Elapsed.TotalSeconds < TestBand.Seconds)
        {
            double before = watch.Elapsed.TotalSeconds;
            byte[] colors = await controller.GetLiveAsync();
            double time = (before + watch.Elapsed.TotalSeconds) / 2;
            // Red is only in the band, the ground is blue.
            int brightest = Enumerable.Range(0, tree.Leds.Count).Max(i => colors[3 * i]);
            int[] lit = [.. Enumerable.Range(0, tree.Leds.Count).Where(i => brightest > 8 && colors[3 * i] > brightest / 2)];
            if (lit.Length >= 3 && time is > 0.5 and < 4.5)
            {
                double[] heights = [.. lit.Select(i => (double)((tree.Leds[i].Y - bottom) / height)).Order()];
                climbing.Add((time, heights[heights.Length / 2], heights[(int)(0.9 * (heights.Length - 1))] - heights[(int)(0.1 * (heights.Length - 1))]));
            }
            else if (lit.Length >= 3 && time is > 5.5 and < 9.5)
            {
                double x = lit.Average(i => tree.Leds[i].X), z = lit.Average(i => tree.Leds[i].Z);
                turning.Add((time, Math.Atan2(x, z) / Math.Tau));
            }
            await Task.Delay(100);
        }
        if (climbing.Count < 5 || turning.Count < 5) return Check("The band of light was seen", false);

        (double rise, double away) = Line([.. climbing.Select(c => (c.Time, c.Height))]);
        double width = climbing.Average(c => c.Spread);
        Console.WriteLine($"The band climbs {rise:0.000} heights a second, at most {away:0.00} heights away from an even movement, and is {width:0.00} heights wide");
        bool good = Check("The band of light rises evenly", rise is > 0.16 and < 0.26 && away < 0.08 && width < 0.25);

        // Without the jump from half a turn to minus half a turn.
        for (int i = 1; i < turning.Count; ++i)
            turning[i] = (turning[i].Time, turning[i].Turn + Math.Round(turning[i - 1].Turn - turning[i].Turn));
        (double round, away) = Line(turning);
        Console.WriteLine($"Then it goes round with {round:0.000} turns a second, at most {away:0.00} turns away from an even movement");
        return Check("... and once round the tree", good && round is > 0.16 and < 0.24 && away < 0.08) && good;
    }

    /// <summary>The straight line nearest to the points: its slope, and the farthest a point is from it.</summary>
    private static (double Slope, double Away) Line(IReadOnlyList<(double X, double Y)> points)
    {
        double x = points.Average(p => p.X), y = points.Average(p => p.Y);
        double slope = points.Sum(p => (p.X - x) * (p.Y - y)) / points.Sum(p => (p.X - x) * (p.X - x));
        return (slope, points.Max(p => Math.Abs(p.Y - y - slope * (p.X - x))));
    }
}
