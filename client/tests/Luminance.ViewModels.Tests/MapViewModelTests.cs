using Luminance.Core.Mapping;
using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.ViewModels.Scans;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Tests;

public sealed class MapViewModelTests
{
    private readonly DemoController _demo = new(leds: 60);
    private readonly Wire _wire;
    private readonly TreeViewModel _tree;

    public MapViewModelTests()
    {
        _wire = new Wire(_demo);
        _tree = new TreeViewModel(new KnownTree("a1b2c3d4e5f6", "Tree", "h", "192.168.1.50"), new KnownTrees(new MemoryStore(), new FakeNetwork(), _ => _wire));
    }

    /// <summary>The page of a scanned tree on which LED 11 was not seen and LED 12 only from one side.</summary>
    private async Task<MapViewModel> OpenAsync()
    {
        LedPosition[] leds = [.. LedMap.Guess(60, 5).Leds.ToArray().Select(p => new LedPosition(p.Index, p.X, p.Y, p.Z,
            p.Index switch { 10 => LedFlags.Interpolated, 11 => LedFlags.DepthGuessed, _ => LedFlags.None }))];
        await _demo.SendMapAsync(new LedMap(leds, 0.3f, 0.02f, 0.05f, MapView.AllSides, 7));
        await _tree.RefreshAsync();
        return new MapViewModel(_tree);
    }

    [Fact]
    public async Task A_chosen_led_shines_on_the_tree()
    {
        MapViewModel page = await OpenAsync();
        Assert.True(page.IsScanned);
        Assert.Equal(["58 measured", "1 seen from one side", "1 placed between neighbours"], page.Groups.Select(g => g.Label));
        page.Select(10);
        Assert.Equal(("LED 11", "not seen, placed between its neighbours"), (page.SelectedLabel, page.SelectedState));
        page.NextCommand.Execute(null);
        Assert.Equal("seen from one side, depth estimated", page.SelectedState);
        page.Select(0);
        page.PreviousCommand.Execute(null);
        Assert.Equal("LED 60", page.SelectedLabel);
        page.Select(null);
        await Task.Delay(50);
        Assert.Equal((TestPicture.None, 0), _wire.Tests[^1]);
        Assert.Contains((TestPicture.Led, 59), _wire.Tests);
    }

    [Fact]
    public async Task Corrections_are_stored()
    {
        MapViewModel page = await OpenAsync();
        Assert.False(page.SaveCommand.CanExecute(null) || page.SwitchOffCommand.CanExecute(null));
        page.Select(5);
        page.SwitchOffCommand.Execute(null);
        Assert.Equal((true, "switched off"), (page.IsSelectedOff, page.SelectedState));
        page.SwitchOffCommand.Execute(null);
        Assert.False(page.IsSelectedOff);
        page.SwitchOffCommand.Execute(null);

        page.Place(new LedPosition(20, 0.1f, 0.5f, 0.2f, LedFlags.ByHand));
        page.Select(20);
        Assert.Equal("moved by hand", page.SelectedState);
        page.Select(30);
        LedPosition a = page.Map[29], b = page.Map[31];
        page.PutBetweenCommand.Execute(null);
        Assert.Equal((a.Y + b.Y) / 2, page.Map[30].Y, 0.001f);

        await page.SaveCommand.ExecuteAsync(null);
        Assert.False(page.HasChanges || page.SaveCommand.CanExecute(null));
        LedMap stored = (await _demo.GetMapAsync())!;
        Assert.Equal((LedFlags.Off, LedFlags.ByHand, LedFlags.Interpolated), (stored[5].Flags, stored[20].Flags, stored[30].Flags));
        Assert.Equal(0.2f, stored[20].Z, 0.001f);
        Assert.NotEqual(7u, stored.Id);
        Assert.Equal(stored.Id, _tree.Picture.Map.Id);
    }

    [Fact]
    public async Task Undo_goes_back_to_what_is_stored()
    {
        MapViewModel page = await OpenAsync();
        page.Select(5);
        page.SwitchOffCommand.Execute(null);
        await page.SaveCommand.ExecuteAsync(null);
        page.Select(6);
        page.SwitchOffCommand.Execute(null);
        page.UndoCommand.Execute(null);
        Assert.Equal((LedFlags.Off, LedFlags.None, false), (page.Map[5].Flags, page.Map[6].Flags, page.HasChanges));
    }

    [Fact]
    public async Task While_an_led_is_moved_the_page_says_what_to_do()
    {
        MapViewModel page = await OpenAsync();
        Assert.False(page.MoveCommand.CanExecute(null));
        page.Select(5);
        page.MoveCommand.Execute(null);
        Assert.Equal((true, "Done", "Touch the place where it really hangs"), (page.IsMoving, page.MoveLabel, page.SelectedState));
        page.NextCommand.Execute(null);    // several LEDs one after another
        Assert.True(page.IsMoving);
        page.MoveCommand.Execute(null);
        Assert.Equal((false, "Move", "measured"), (page.IsMoving, page.MoveLabel, page.SelectedState));
        page.MoveCommand.Execute(null);
        page.Select(null);
        Assert.False(page.IsMoving);
    }

    [Fact]
    public async Task Corrections_can_be_dropped()
    {
        MapViewModel page = await OpenAsync();
        page.Select(0);
        page.PutBetweenCommand.Execute(null);    // the first LED has only one neighbour
        Assert.Equal(page.Map[1].X, page.Map[0].X);
        Assert.True(page.HasChanges);
        page.UndoCommand.Execute(null);
        Assert.False(page.HasChanges);
        Assert.Equal(7u, page.Map.Id);
    }
}
