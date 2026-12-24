using System.Numerics;
using Luminance.Core.Code;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;

namespace Luminance.Core.Tests.Imaging;

/// <summary>A simulated tree with a phone in front of it.</summary>
internal sealed class Scene
{
    public const int Level = 20;

    public VirtualTree Tree { get; }
    public VirtualCamera Camera { get; }
    public ScanSeries Series { get; }

    public Scene(int leds, int seed, float turn = 0f, CameraSettings? settings = null)
    {
        Tree = VirtualTree.Create(leds, seed);
        Camera = new VirtualCamera(Tree, turn, seed, settings);
        Series = new ScanSeries(leds);
    }

    /// <summary>The 16 pictures of a scan.</summary>
    /// <param name="order">Which colour comes out for red, green and blue if the string is set up wrongly.</param>
    public Photo[] TakeAll(int[]? order = null)
    {
        var photos = new Photo[ScanSeries.Pictures];
        for (int picture = 0; picture < photos.Length; ++picture)
        {
            var drive = new byte[3 * Series.Leds];
            for (int led = 0; led < Series.Leds; ++led)
            {
                if (Series.ColorOf(led, picture) is var color and not ScanColor.Dark)
                    drive[3 * led + (order is null ? (int)color - 1 : order[(int)color - 1])] = Level;
            }
            photos[picture] = new Photo(Camera.Width, Camera.Height);
            Camera.Take(drive, photos[picture]);
        }
        return photos;
    }

    /// <summary>Share of the LEDs the camera sees that were found where they are.</summary>
    public double Found(ViewReading reading)
    {
        int[] visible = [.. Enumerable.Range(0, Series.Leds).Where(Camera.Sees)];
        return visible.Count(led => reading.Leds.TryGetValue(led, out Spot s) && IsAt(led, s)) / (double)visible.Length;
    }

    /// <summary>Share of the numbers read that belong somewhere else: a reflection, or a wrong number.</summary>
    public double Elsewhere(ViewReading reading) => reading.Leds.Count(p => !IsAt(p.Key, p.Value)) / (double)Math.Max(reading.Leds.Count, 1);

    private bool IsAt(int led, Spot s) => Vector2.Distance(new Vector2(s.X, s.Y), Camera.PlaceOf(led)) < 15f;

    /// <summary>
    /// What a perfect reader would deliver for a camera at some place, without calculating pictures.
    /// </summary>
    /// <param name="exact">Spread of the error in pixels.</param>
    public static ScannedView Perfect(VirtualTree tree, float turn, int seed, float exact = 0.7f)
    {
        var random = new Random(seed);
        var camera = new VirtualCamera(tree, turn, seed, roll: 0.05f * (random.NextSingle() - 0.5f));
        Dictionary<int, Spot> leds = Enumerable.Range(0, tree.Leds.Count).Where(camera.Sees)
            .ToDictionary(led => led, led => new Spot(camera.PlaceOf(led).X + Error(), camera.PlaceOf(led).Y + Error(), 1f));
        return new ScannedView(ReadingOf(camera.Width, camera.Height, leds), new Viewpoint(1400f) { Up = camera.Up });

        float Error() => exact * 2f * (random.NextSingle() + random.NextSingle() - 1f);
    }

    public static ViewReading ReadingOf(int width, int height, Dictionary<int, Spot> leds) =>
        new(width, height, ViewQuality.Good, [.. leds.Select(p => new ReadSpot(p.Value, p.Key))], leds, 1, 0, 0);
}
