using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Device.Scanning;

namespace Luminance.Lab;

/// <summary>Repeats the calculation from recorded photos.</summary>
internal static class Replay
{
    public static bool Run(string folder, string? mapFile)
    {
        ScanRecord record = ScanRecord.Open(folder);
        Console.WriteLine($"{record.Leds} LEDs, {record.Views} views. {record.Origin}");
        var reader = new ViewReader(new ScanSeries(record.Leds));
        var session = new ScanSession(record.Leds);
        for (int view = 0; view < record.Views; ++view)
        {
            Photo[] photos = record.PhotosOf(view);
            var scanned = new ScannedView(reader.Read(photos), record.ViewpointOf(view));
            Report.View($"View {view + 1}", scanned, More(photos, scanned));
            session.AddAsync(scanned).GetAwaiter().GetResult();
        }
        if (record.ReadRefused() is { } last)
        {
            var refused = new ScannedView(reader.Read(last.Photos), last.Viewpoint);
            Report.View("Last view that could not be used", refused, More(last.Photos, refused));
        }
        Report.Map(session);
        if (session.Result is null) return false;
        if (mapFile is not null) File.WriteAllBytes(mapFile, session.Result.Map.ToFile());
        return true;
    }

    private static string More(Photo[] photos, ScannedView view) => $", {photos[0].Width} x {photos[0].Height}, focal length {view.Viewpoint.Focal:0} px";
}
