using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.ViewModels.Scans;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Tests;

public sealed class ScanConnectionTests
{
    [Fact]
    public async Task A_lost_connection_is_made_again()
    {
        var demo = new DemoController(leds: 60);
        using var tree = new TreeViewModel(new KnownTree("a1b2c3d4e5f6", "Tree", "h", "192.168.1.50"), new KnownTrees(new MemoryStore(), new FakeNetwork(), _ => new Wire(demo)));
        await tree.RefreshAsync();
        await using var page = new ScanViewModel(tree);
        await page.BeginAsync(new DemoCamera(demo));
        // Somebody else starts a scan and ends it: the pictures of this one are gone.
        await using (IScanLink other = await demo.StartScanAsync())
        {
        }
        await page.TakeCommand.ExecuteAsync(null);
        Assert.Null(page.Problem);
        Assert.True(page.CanFinish);
    }

    [Fact]
    public async Task Leaving_the_page_ends_the_scan()
    {
        var demo = new DemoController(leds: 60);
        using var tree = new TreeViewModel(new KnownTree("a1b2c3d4e5f6", "Tree", "h", "192.168.1.50"), new KnownTrees(new MemoryStore(), new FakeNetwork(), _ => new Wire(demo)));
        await tree.RefreshAsync();
        var page = new ScanViewModel(tree);
        await page.BeginAsync(new DemoCamera(demo));
        Task taking = page.TakeCommand.ExecuteAsync(null);
        await Task.Delay(300);
        await page.DisposeAsync();
        await taking;
        Assert.Equal("none", (await demo.GetStatusAsync()).Showing);
        Assert.Null(page.Result);
    }
}
