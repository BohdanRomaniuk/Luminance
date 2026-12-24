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
    private const string Description = "scan.json", Refused = "refused";

    private readonly string _folder;

    private ScanRecord(string folder, ScanDescription description)
    {
        _folder = folder;
        Content = description;
    }

    private ScanDescription Content { get; set; }

    public int Leds => Content.Leds;
    public int Views => Content.Views.Count;

    /// <summary>There are also the photos of a view that could not be used.</summary>
    public bool HasRefused => Content.Refused is not null;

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
        Write(photos, NameOf(Views));
        Content = Content with { Views = [.. Content.Views, Describe(viewpoint, levels)] };
        Save();
    }

    /// <summary>
    /// Keeps a view that could not be used, since its photos are the ones that show why. Only the last of them:
    /// a user who tries again and again would fill the memory of the phone.
    /// </summary>
    public void AddRefused(IReadOnlyList<Photo> photos, Viewpoint viewpoint, IReadOnlyList<int> levels)
    {
        Write(photos, Refused);
        Content = Content with { Refused = Describe(viewpoint, levels) };
        Save();
    }

    public void RemoveLast()
    {
        if (Content.Views.Count == 0) return;
        Content = Content with { Views = [.. Content.Views.SkipLast(1)] };
        Save();
        for (int picture = 0; picture < ScanSeries.Pictures; ++picture) File.Delete(PathOf(NameOf(Views), picture));
    }

    public Viewpoint ViewpointOf(int view) => ViewpointFrom(Content.Views[view]);

    public Photo[] PhotosOf(int view) => Read(NameOf(view));

    /// <summary>The last view that could not be used; null if there was none.</summary>
    public (Photo[] Photos, Viewpoint Viewpoint)? ReadRefused() => Content.Refused is { } view ? (Read(Refused), ViewpointFrom(view)) : null;

    /// <summary>Packs everything into one file.</summary>
    public void ToZip(string path)
    {
        File.Delete(path);
        // The photos are compressed already.
        ZipFile.CreateFromDirectory(_folder, path, CompressionLevel.NoCompression, includeBaseDirectory: false);
    }

    private void Write(IReadOnlyList<Photo> photos, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(photos.Count, ScanSeries.Pictures);
        Parallel.For(0, photos.Count, picture =>
        {
            using FileStream file = File.Create(PathOf(name, picture));
            Png.Write(photos[picture], file);
        });
    }

    private Photo[] Read(string name)
    {
        var photos = new Photo[ScanSeries.Pictures];
        Parallel.For(0, photos.Length, picture =>
        {
            using FileStream file = File.OpenRead(PathOf(name, picture));
            photos[picture] = Png.Read(file);
        });
        return photos;
    }

    private static ViewDescription Describe(Viewpoint viewpoint, IReadOnlyList<int> levels) =>
        new(viewpoint.Focal, viewpoint.CentreX, viewpoint.CentreY, viewpoint.Up is { } up ? [up.X, up.Y, up.Z] : null, viewpoint.Turn, levels);

    private static Viewpoint ViewpointFrom(ViewDescription view) => new(view.Focal)
    {
        CentreX = view.CentreX,
        CentreY = view.CentreY,
        Turn = view.Turn,
        Up = view.Up is [var x, var y, var z] ? new Vector3(x, y, z) : null,
    };

    private static string NameOf(int view) => string.Create(CultureInfo.InvariantCulture, $"view{view + 1}");

    private string PathOf(string view, int picture) => Path.Combine(_folder, string.Create(CultureInfo.InvariantCulture, $"{view}-{picture + 1:00}.png"));

    private void Save() => File.WriteAllText(Path.Combine(_folder, Description), JsonSerializer.Serialize(Content, ScanJson.Default.ScanDescription));
}

internal sealed record ScanDescription(int Leds, string Origin, IReadOnlyList<ViewDescription> Views, ViewDescription? Refused = null);

internal sealed record ViewDescription(float Focal, float? CentreX, float? CentreY, float[]? Up, float? Turn, IReadOnlyList<int> Levels);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(ScanDescription))]
internal sealed partial class ScanJson : JsonSerializerContext;
