using System.IO.Compression;
using System.Numerics;
using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Device.Scanning;

namespace Luminance.Device.Tests.Scanning;

public sealed class ScanRecordTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("luminance").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Photo[] Photos(int seed) => [.. Enumerable.Range(0, ScanSeries.Pictures).Select(i =>
    {
        var photo = new Photo(37, 23);
        new Random(seed + i).NextBytes(photo.Rgb);
        return photo;
    })];

    [Fact]
    public void A_scan_can_be_repeated_from_its_file()
    {
        string folder = Path.Combine(_folder, "scan"), zip = Path.Combine(_folder, "scan.zip"), unpacked = Path.Combine(_folder, "again");
        var second = new Viewpoint(1234.5f) { CentreX = 18f, CentreY = 11f, Up = new Vector3(0.1f, -0.98f, 0.05f), Turn = 0.25f };
        ScanRecord record = ScanRecord.Create(folder, 300, "Test phone");
        record.Add(Photos(1), new Viewpoint(1400f), [20, 12, 20]);
        record.Add(Photos(100), second, [30, 18, 30]);
        record.ToZip(zip);

        ZipFile.ExtractToDirectory(zip, unpacked);
        ScanRecord again = ScanRecord.Open(unpacked);
        Assert.Equal((300, 2, "Test phone"), (again.Leds, again.Views, again.Origin));
        Assert.Equal([new Viewpoint(1400f), second], [again.ViewpointOf(0), again.ViewpointOf(1)]);
        Assert.Equal(Photos(100).Select(p => p.Rgb), again.PhotosOf(1).Select(p => p.Rgb));
    }

    [Fact]
    public void A_view_can_be_taken_back_and_a_new_scan_replaces_the_old_one()
    {
        ScanRecord record = ScanRecord.Create(_folder, 300, "");
        record.Add(Photos(1), new Viewpoint(1400f), [20, 12, 20]);
        record.Add(Photos(2), new Viewpoint(1400f), [20, 12, 20]);
        record.RemoveLast();
        Assert.Equal(1, ScanRecord.Open(_folder).Views);
        Assert.Equal(ScanSeries.Pictures, Directory.GetFiles(_folder, "*.png").Length);

        ScanRecord.Create(_folder, 100, "");
        Assert.Equal((100, 0), (ScanRecord.Open(_folder).Leds, ScanRecord.Open(_folder).Views));
        Assert.Empty(Directory.GetFiles(_folder, "*.png"));
    }

    [Fact]
    public void The_last_view_that_could_not_be_used_is_kept_too()
    {
        ScanRecord record = ScanRecord.Create(_folder, 300, "");
        Assert.True(!record.HasRefused && record.ReadRefused() is null);
        record.AddRefused(Photos(1), new Viewpoint(1400f), [20, 12, 20]);
        record.Add(Photos(2), new Viewpoint(1400f), [20, 12, 20]);
        record.AddRefused(Photos(3), new Viewpoint(1500f), [60, 40, 60]);
        record.RemoveLast();

        ScanRecord again = ScanRecord.Open(_folder);
        Assert.Equal((0, true), (again.Views, again.HasRefused));
        (Photo[] photos, Viewpoint viewpoint) = again.ReadRefused()!.Value;
        Assert.Equal(new Viewpoint(1500f), viewpoint);
        Assert.Equal(Photos(3).Select(p => p.Rgb), photos.Select(p => p.Rgb));
        Assert.Equal(ScanSeries.Pictures, Directory.GetFiles(_folder, "*.png").Length);
    }

    [Fact]
    public void Another_folder_is_not_deleted()
    {
        string own = Path.Combine(_folder, "letter.txt");
        File.WriteAllText(own, "keep me");
        ScanRecord.Create(_folder, 100, "");
        Assert.True(File.Exists(own));
        File.Delete(Path.Combine(_folder, "scan.json"));
        Assert.Throws<InvalidDataException>(() => ScanRecord.Open(_folder));
    }
}
