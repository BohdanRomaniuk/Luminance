using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.Device.Scanning;
using Luminance.ViewModels.Scans;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Tests;

public sealed class ScanViewModelTests
{
    [Fact]
    public async Task The_page_leads_round_the_tree_and_stores_the_map()
    {
        string folder = Directory.CreateTempSubdirectory("luminance").FullName;
        using var demo = new DemoController(leds: 130, seed: 4);
        using var tree = new TreeViewModel(new KnownTree("a1b2c3d4e5f6", "Tree", "h", "192.168.1.50"), new KnownTrees(new MemoryStore(), new FakeNetwork(), _ => new Wire(demo)));
        await tree.RefreshAsync();
        ScanRecord? record = null;
        await using var page = new ScanViewModel(tree, leds => record = ScanRecord.Create(folder, leds, "Test"));
        var camera = new DemoCamera(demo);
        bool finished = false;
        page.Finished += () => finished = true;

        Assert.True(page.IsIntroduction && !page.TakeCommand.CanExecute(null));
        Assert.True(await page.BeginAsync(camera));
        Assert.Equal((ScanPhase.Aiming, "Stand in front of the tree", false), (page.Phase, page.Headline, page.CanFinish));

        await page.TakeCommand.ExecuteAsync(null);
        Assert.Null(page.Problem);
        Assert.Equal((ScanPhase.Aiming, "Go a quarter round the tree to the right", true), (page.Phase, page.Headline, page.CanFinish));
        Assert.Matches(@"^\d+ of 130 LEDs found$", page.FoundLabel);

        // The user drops this view and takes it once more.
        await page.TakeBackCommand.ExecuteAsync(null);
        Assert.Equal(("", 0f, 0), (page.FoundLabel, page.Target, page.Places.Count));

        for (int i = 0; i < 8 && page.Phase == ScanPhase.Aiming; ++i)
        {
            camera.Turn = page.Target!.Value;
            page.Follow();
            if (page.Places.Count > 0) Assert.InRange(Math.Abs(page.Here!.Value - camera.Turn), 0f, 0.02f);
            await page.TakeCommand.ExecuteAsync(null);
            Assert.Null(page.Problem);
        }
        Assert.Equal((ScanPhase.Enough, "The tree is seen from all sides"), (page.Phase, page.Headline));
        Assert.InRange(page.Places.Count, 4, 6);

        // Nobody has to go on, but another view makes the map more exact.
        Assert.StartsWith("You can finish now.", page.Instruction);
        int enough = page.Places.Count;
        camera.Turn += 0.12f;
        await page.TakeCommand.ExecuteAsync(null);
        Assert.Equal((null, enough + 1, ScanPhase.Enough), (page.Problem, page.Places.Count, page.Phase));

        await page.FinishCommand.ExecuteAsync(null);
        Assert.True(finished);
        Assert.Equal(page.Places.Count, record!.Views);
        Assert.Equal((false, MapView.AllSides), (tree.NeedsScan, tree.Picture.Map.View));
        Assert.Equal("none", (await demo.GetStatusAsync()).Showing);
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task The_photos_of_a_view_that_failed_are_kept()
    {
        string folder = Directory.CreateTempSubdirectory("luminance").FullName;
        using var demo = new DemoController(leds: 60);
        using var tree = new TreeViewModel(new KnownTree("a1b2c3d4e5f6", "Tree", "h", "192.168.1.50"), new KnownTrees(new MemoryStore(), new FakeNetwork(), _ => new Wire(demo)));
        await tree.RefreshAsync();
        await using var page = new ScanViewModel(tree, leds => ScanRecord.Create(folder, leds, "Test"));
        var camera = new RestlessCamera(new DemoCamera(demo));
        await page.BeginAsync(camera);

        await page.TakeCommand.ExecuteAsync(null);
        Assert.NotNull(page.Problem);
        Assert.Equal((ScanPhase.Aiming, false), (page.Phase, page.CanFinish));
        // The tree shows again which LEDs are missing: all of them.
        Assert.All((await demo.GetLiveAsync()).Chunk(3), led => Assert.True(led[0] > 0 && led[1] == 0 && led[2] == 0));

        camera.IsHeldStill = true;
        await page.TakeCommand.ExecuteAsync(null);
        Assert.Null(page.Problem);
        await page.FinishCommand.ExecuteAsync(null);    // waits for the photos
        ScanRecord record = ScanRecord.Open(folder);
        Assert.Equal((1, true), (record.Views, record.HasRefused));
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>Somebody walks about with the phone while the pictures are taken.</summary>
    private sealed class RestlessCamera(DemoCamera camera) : IPhotoSource
    {
        public bool IsHeldStill { get; set; }
        public Viewpoint Viewpoint => camera.Viewpoint;

        public Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel)
        {
            if (!IsHeldStill) camera.Turn += 0.07f;
            return camera.NextAsync(from, reuse, cancel);
        }
    }
}
