using Luminance.Device.Scanning;

namespace Luminance.App;

/// <summary>The photos of the last scan. If it has gone wrong, they show why.</summary>
internal static class LastScan
{
    private static string Folder => Path.Combine(FileSystem.Current.CacheDirectory, "scan");
    private static string Packed => Path.Combine(FileSystem.Current.CacheDirectory, "luminance-scan.zip");

    /// <summary>Begins to store a new scan; the one before is deleted. Null if the memory is full.</summary>
    public static ScanRecord? Begin(int leds)
    {
        try
        {
            File.Delete(Packed);
            return ScanRecord.Create(Folder, leds, $"{DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}, {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}, Luminance {AppInfo.Current.VersionString}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static bool Exists
    {
        get
        {
            try
            {
                return ScanRecord.Open(Folder) is { Views: > 0 } or { HasRefused: true };
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>Lets the user send the photos to somebody or store them.</summary>
    public static async Task ShareAsync(string title)
    {
        await Task.Run(() => ScanRecord.Open(Folder).ToZip(Packed));
        await Share.Default.RequestAsync(new ShareFileRequest(title, new ShareFile(Packed, "application/zip")));
    }
}
