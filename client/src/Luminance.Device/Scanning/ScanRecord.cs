using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;

namespace Luminance.Device.Scanning;

/// <summary>
/// The photos of a scan in a folder, together with what is needed to repeat the calculation:
/// a tree on which the scan has failed can then be examined on a computer.
/// </summary>
public sealed class ScanRecord
{
    private const string Description = "scan.json";

    private readonly string _folder;

    private ScanRecord(string folder, ScanDescription description)
    {
        _folder = folder;
        Content = description;
    }

    private ScanDescription Content { get; set; }

    public int Leds => Content.Leds;
    public int Views => Content.Views.Count;

    /// <summary>Phone, version of the application and the like.</summary>
    public string Origin => Content.Origin;

    /// <summary>Starts a new record; one that is in the folder already is deleted.</summary>
    public static ScanRecord Create(string folder, int leds, string origin)
    {
        if (File.Exists(Path.Combine(folder, Description))) Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        var record = new ScanRecord(folder, new ScanDescription(leds, origin, []));
        record.Save();
        return record;
    }

    /// <exception cref="InvalidDataException">There is no record of a scan in this folder.</exception>
    public static ScanRecord Open(string folder)
    {
        string path = Path.Combine(folder, Description);
        if (!File.Exists(path)) throw new InvalidDataException("There is no scan in this folder.");
        try
        {
            return new ScanRecord(folder, JsonSerializer.Deserialize(File.ReadAllText(path), ScanJson.Default.ScanDescription)
                ?? throw new InvalidDataException("The description of the scan is empty."));
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The description of the scan is damaged.", e);
        }
    }

    public void Add(IReadOnlyList<Photo> photos, Viewpoint viewpoint, IReadOnlyList<int> levels)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(photos.Count, ScanSeries.Pictures);
        int view = Content.Views.Count;
        Parallel.For(0, photos.Count, picture =>
        {
            using FileStream file = File.Create(PathOf(view, picture));
            Png.Write(photos[picture], file);
        });
        float[]? up = viewpoint.Up is { } u ? [u.X, u.Y, u.Z] : null;
        Content = Content with { Views = [.. Content.Views, new ViewDescription(viewpoint.Focal, viewpoint.CentreX, viewpoint.CentreY, up, viewpoint.Turn, levels)] };
        Save();
    }

    public void RemoveLast()
    {
        if (Content.Views.Count == 0) return;
        Content = Content with { Views = [.. Content.Views.SkipLast(1)] };
        Save();
        for (int picture = 0; picture < ScanSeries.Pictures; ++picture) File.Delete(PathOf(Content.Views.Count, picture));
    }

    public Viewpoint ViewpointOf(int view)
    {
        ViewDescription v = Content.Views[view];
        return new Viewpoint(v.Focal) { CentreX = v.CentreX, CentreY = v.CentreY, Turn = v.Turn, Up = v.Up is [var x, var y, var z] ? new Vector3(x, y, z) : null };
    }

    public Photo[] PhotosOf(int view)
    {
        var photos = new Photo[ScanSeries.Pictures];
        Parallel.For(0, photos.Length, picture =>
        {
            using FileStream file = File.OpenRead(PathOf(view, picture));
            photos[picture] = Png.Read(file);
        });
        return photos;
    }

    /// <summary>Packs everything into one file.</summary>
    public void ToZip(string path)
    {
        File.Delete(path);
        // The photos are compressed already.
        ZipFile.CreateFromDirectory(_folder, path, CompressionLevel.NoCompression, includeBaseDirectory: false);
    }

    private string PathOf(int view, int picture) =>
        Path.Combine(_folder, string.Create(CultureInfo.InvariantCulture, $"view{view + 1}-{picture + 1:00}.png"));

    private void Save() => File.WriteAllText(Path.Combine(_folder, Description), JsonSerializer.Serialize(Content, ScanJson.Default.ScanDescription));
}

internal sealed record ScanDescription(int Leds, string Origin, IReadOnlyList<ViewDescription> Views);

internal sealed record ViewDescription(float Focal, float? CentreX, float? CentreY, float[]? Up, float? Turn, IReadOnlyList<int> Levels);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(ScanDescription))]
internal sealed partial class ScanJson : JsonSerializerContext;
