using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Device.Scanning;

namespace Luminance.Device.Tests.Scanning;

public sealed class ScanSessionTests
{
    private const int Leds = 150;
    private static readonly VirtualTree Tree = VirtualTree.Create(Leds, seed: 5);

    /// <summary>A view as the scanner delivers it, without waiting for it.</summary>
    private static ScannedView From(float turn, float gain = 51f)
    {
        var series = new Core.Code.ScanSeries(Leds);
        var camera = new VirtualCamera(Tree, turn, seed: 9, new CameraSettings { Gain = gain });
        var photos = new Photo[Core.Code.ScanSeries.Pictures];
        for (int picture = 0; picture < photos.Length; ++picture)
        {
            var drive = new byte[3 * Leds];
            for (int led = 0; led < Leds; ++led)
            {
                if (series.ColorOf(led, picture) is var color and not Core.Code.ScanColor.Dark) drive[3 * led + (int)color - 1] = 20;
            }
            photos[picture] = new Photo(640, 1152);
            camera.Take(drive, photos[picture]);
        }
        return new ScannedView(new ViewReader(series).Read(photos), new Viewpoint(1400f) { Up = camera.Up });
    }

    [Fact]
    public async Task The_way_leads_round_the_tree_in_quarters()
    {
        var session = new ScanSession(Leds);
        Assert.Equal((0f, null), (session.Next(), session.Result));

        Assert.True(await session.AddAsync(From(0f)));
        Assert.InRange(session.Next()!.Value, 0.24f, 0.26f);
        int first = session.Found.Count;

        Assert.True(await session.AddAsync(From(0.25f)));
        Assert.InRange(session.Next()!.Value, 0.47f, 0.53f);
        Assert.True(session.Found.Count > first);

        Assert.True(await session.AddAsync(From(0.5f)));
        Assert.InRange(session.Next()!.Value, 0.72f, 0.78f);

        Assert.True(await session.AddAsync(From(0.75f)));
        Assert.Equal(4, session.Result!.Places.Count(p => p is not null));

        // The last view can be taken back; then it is wanted again.
        await session.RemoveLastAsync();
        Assert.Equal(3, session.Views.Count);
        Assert.InRange(session.Next()!.Value, 0.72f, 0.78f);
    }

    [Fact]
    public async Task A_bad_view_is_not_kept()
    {
        var session = new ScanSession(Leds);
        Assert.False(await session.AddAsync(From(0f, gain: 0f)));
        Assert.Empty(session.Views);
        Assert.Null(session.Result);
    }
}
