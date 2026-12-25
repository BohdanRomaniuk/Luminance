using Luminance.Core.Mapping;
using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.ViewModels.Effects;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Tests;

public sealed class TreeViewModelTests
{
    private readonly DemoController _demo = new(leds: 120);
    private readonly FakeNetwork _network = new();
    private readonly MemoryStore _store;
    private readonly Wire _wire;
    private readonly Dictionary<string, Wire> _reachable;
    private readonly TreeViewModel _tree;

    public TreeViewModelTests()
    {
        var known = new KnownTree("a1b2c3d4e5f6", "Tree", "luminance-e5f6", "192.168.1.50");
        _store = new MemoryStore(known);
        _wire = new Wire(_demo);
        _reachable = new() { ["192.168.1.50"] = _wire };
        _tree = new TreeViewModel(known, new KnownTrees(_store, _network, address => _reachable[address].Open()));
    }

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 300 && !done(); ++i) await Task.Delay(10);
        Assert.True(done());
    }

    private EffectItem Item(string key) => _tree.Groups.SelectMany(g => g.Effects).First(e => e.Key == key);

    [Fact]
    public async Task The_page_shows_what_the_tree_does()
    {
        Assert.False(_tree.HasAnswered);
        await _tree.RefreshAsync();
        Assert.True(_tree.HasAnswered);
        Assert.Equal((true, true, 50.0, "Candy cane", "Demo"), (_tree.IsOnline, _tree.IsOn, _tree.Brightness, _tree.State, _tree.Name));
        Assert.Equal(["Colours", "Turning", "Moving", "Nature", "Sparkle", "Pictures"], _tree.Groups.Select(g => g.Name));
        Assert.Equal(23, _tree.Groups.Sum(g => g.Effects.Count));
        Assert.Equal("candycane", _tree.Current?.Key);
        Assert.True(Item("candycane").IsCurrent);
        Assert.True(Item("solid").IsFavourite);
        Assert.False(Item("text").IsFavourite);
        Assert.Equal((true, 120), (_tree.NeedsScan, _tree.Picture.Map.Count));
        Assert.Equal("candycane", _tree.Picture.Player?.Effect.Key);
        // Nothing was sent back.
        Assert.Empty(_wire.Settings);
        // A changed name is remembered.
        Assert.Equal("Demo", _store.Trees[0].Name);
    }

    [Fact]
    public async Task Sliders_send_only_the_newest_value()
    {
        await _tree.RefreshAsync();
        _wire.Slowness = TimeSpan.FromMilliseconds(60);
        for (int i = 51; i <= 90; ++i) _tree.Brightness = i;
        await Until(() => _wire.Settings.Count > 0 && _wire.Settings[^1]["brightness"] == "90");
        Assert.InRange(_wire.Settings.Count, 1, 3);
        Assert.Equal(90, (await _demo.GetStatusAsync()).Brightness);

        // An answer from before the change does not throw the slider back.
        await _tree.RefreshAsync();
        Assert.Equal(90, _tree.Brightness);
    }

    [Fact]
    public async Task An_effect_is_chosen_and_changed()
    {
        await _tree.RefreshAsync();
        _tree.IsOn = false;
        await Until(() => _wire.Settings.Count == 1);
        Assert.Equal("Off", _tree.State);

        _tree.ShowCommand.Execute(Item("gradient"));
        Assert.Equal((true, "Gradient", "gradient"), (_tree.IsOn, _tree.State, _tree.Picture.Player?.Effect.Key));
        await Until(() => _wire.Effects.Count == 1);

        using var page = new EffectViewModel(_tree, Item("gradient"));
        Assert.Equal(["speed", "palette", "dir", "spread"], page.Params.Select(p => p.Key));
        var speed = Assert.IsType<RangeParam>(page.Params[0]);
        Assert.Equal((-300.0, 300.0, 50.0, "50 %"), (speed.Lowest, speed.Highest, speed.Position, speed.Label));
        speed.Position = -120.4;
        var palette = Assert.IsType<PaletteParam>(page.Params[1]);
        Assert.Equal((15, 8, true), (palette.Items.Count, ((PaletteItem)palette.Items[3]).Stops.Count, palette.Items[5].IsChosen));
        palette.ChooseCommand.Execute(palette.Items[3]);
        Assert.Equal([3], palette.Items.Where(i => i.IsChosen).Select(i => i.Number));
        var direction = Assert.IsType<ChoiceParam>(page.Params[2]);
        Assert.Equal(["up", "around", "left to right", "inside out"], direction.Items.Select(i => i.Name));
        direction.ChooseCommand.Execute(direction.Items[2]);

        Assert.Equal([-120, 3, 2, 60], _tree.Picture.Player!.Values);
        await Until(() => _wire.Effects.Count > 1);
        await Task.Delay(100);
        EffectState stored = (await _demo.GetEffectsAsync()).Effects.First(e => e.Key == "gradient");
        Assert.Equal([-120, 3, 2, 60], stored.Params.Select(p => p.Value));

        page.ResetCommand.Execute(null);
        Assert.Equal((50.0, true, true), (speed.Position, palette.Items[5].IsChosen, direction.Items[0].IsChosen));
        await Until(() => _wire.Effects[^1].Reset);
    }

    [Fact]
    public async Task Changed_values_do_not_jump_back()
    {
        await _tree.RefreshAsync();
        using var page = new EffectViewModel(_tree, Item("candycane"));
        var speed = (RangeParam)page.Params.First(p => p.Key == "speed");
        ColorParam color = page.Params.OfType<ColorParam>().First();
        speed.Position = 40;
        color.Rgb = 0x00C814;
        await Until(() => _wire.Effects.Count > 0);

        // For a moment the page does not listen to the controller. What counts is what it takes over afterwards.
        await Task.Delay(1700);
        await _tree.RefreshAsync();
        Assert.Equal((40.0, 0x00C814), (speed.Position, color.Rgb));

        // Somebody else changes something at the same time.
        await _demo.ShowEffectAsync(new EffectChoice("candycane", new Dictionary<string, int> { [color.Key] = 0x0032FF }));
        speed.Position = 60;
        await Until(() => _wire.Effects[^1].Values?.Values.Contains(60) == true);
        await Task.Delay(1700);
        await _tree.RefreshAsync();
        Assert.Equal((60.0, 0x0032FF), (speed.Position, color.Rgb));
    }

    [Fact]
    public async Task An_answer_that_is_older_than_a_change_does_not_undo_it()
    {
        await _tree.RefreshAsync();
        using var page = new EffectViewModel(_tree, Item("candycane"));
        var speed = (RangeParam)page.Params.First(p => p.Key == "speed");
        await _demo.ChangeSettingsAsync(new Dictionary<string, string> { ["brightness"] = "70" });    // by somebody else, so everything is fetched anew
        _wire.Meanwhile = () =>
        {
            _wire.Slowness = TimeSpan.FromMilliseconds(50);    // the change reaches the controller only after the answer has come
            speed.Position = 40;
            return Task.CompletedTask;
        };
        await _tree.RefreshAsync();
        await Until(() => _wire.Effects.Count > 0);
        await Task.Delay(1700);
        await _tree.RefreshAsync();
        Assert.Equal((40.0, 70.0), (speed.Position, _tree.Brightness));
    }

    [Fact]
    public async Task A_slider_does_not_tremble_while_it_is_moved()
    {
        await _tree.RefreshAsync();
        using var page = new SettingsViewModel(_tree);
        var seen = new List<double>();
        page.PropertyChanged += (_, _) => seen.Add(page.Blend);
        _wire.Meanwhile = () =>
        {
            page.Blend = 2.5;    // moved on while the answer to the first value is on its way
            return Task.CompletedTask;
        };
        page.Blend = 2;
        await Until(() => _wire.Settings.Count == 2);
        await Task.Delay(50);
        Assert.Equal(2.5, page.Blend);
        Assert.Equal(seen.Order(), seen);
    }

    [Fact]
    public async Task A_change_that_does_not_arrive_is_taken_back()
    {
        await _tree.RefreshAsync();
        using var page = new EffectViewModel(_tree, Item("candycane"));
        var speed = (RangeParam)page.Params.First(p => p.Key == "speed");
        double before = speed.Position;
        _wire.IsCut = true;
        speed.Position = 40;
        await Until(() => _tree.HasProblem);
        _wire.IsCut = false;
        await Task.Delay(1700);
        await _tree.RefreshAsync();
        Assert.Equal(before, speed.Position);
    }

    [Fact]
    public async Task A_slider_counts_even_if_another_effect_is_chosen_at_once()
    {
        await _tree.RefreshAsync();
        using var page = new EffectViewModel(_tree, Item("candycane"));
        _wire.Slowness = TimeSpan.FromMilliseconds(40);
        var speed = (RangeParam)page.Params.First(p => p.Key == "speed");
        speed.Position = 40;
        speed.Position = 45;
        _tree.ShowCommand.Execute(Item("snowfall"));    // only looked at in passing
        _tree.ShowCommand.Execute(Item("fire"));
        await Until(() => _wire.Effects.Any(e => e.Key == "fire"));
        Assert.Equal(["candycane", "candycane", "fire"], _wire.Effects.Select(e => e.Key));
        EffectCatalogue stored = await _demo.GetEffectsAsync();
        Assert.Equal(45, stored.Effects.First(e => e.Key == "candycane").Params.First(p => p.Key == "speed").Value);
    }

    [Fact]
    public async Task Text_and_favourites_are_kept_in_the_controller()
    {
        await _tree.RefreshAsync();
        using var page = new EffectViewModel(_tree, Item("text"));
        Assert.Equal((true, "Merry Christmas!", false), (page.HasText, page.Message, page.IsFavourite));
        page.Message = "З Різдвом!";
        page.IsFavourite = true;
        await Until(() => _wire.Effects.Count > 0 && _wire.Settings.Count > 0);
        await Task.Delay(50);
        Assert.Equal("З Різдвом!", (await _demo.GetEffectsAsync()).Text);

        // More than the controller can store.
        page.Message = new string('ї', 60);
        await Until(() => _wire.Effects[^1].Text?.Length == 47);
        Assert.Equal((1 << 19) - 1 | 1 << 21, (await _demo.GetSettingsAsync())["favourites"]);

        // The hearts in the list have a meaning only when the effects change by themselves.
        Assert.DoesNotContain(_tree.Groups.SelectMany(g => g.Effects), i => i.IsInTurn);
        await _demo.ChangeSettingsAsync(new Dictionary<string, string> { ["rotate"] = "1" });
        for (int i = 0; i < 40 && !Item("text").IsInTurn; ++i)
        {
            await Task.Delay(100);    // for a moment after a change of its own, the page does not listen
            await _tree.RefreshAsync();
        }
        Assert.True(Item("text").IsInTurn);
        Assert.False(Item("picture").IsInTurn);
    }

    [Fact]
    public async Task Who_leaves_at_once_does_not_lose_the_last_change()
    {
        await _tree.RefreshAsync();
        _wire.Slowness = TimeSpan.FromMilliseconds(60);
        _tree.Brightness = 60;
        _tree.Brightness = 70;    // waits until the first change has arrived
        _tree.Dispose();
        Assert.False(_wire.IsClosed);
        await Until(() => _wire.IsClosed);
        Assert.Equal(70, (await _demo.GetStatusAsync()).Brightness);
        Assert.False(_tree.HasProblem);
    }

    [Fact]
    public async Task Changes_made_elsewhere_arrive()
    {
        await _tree.RefreshAsync();
        using var page = new EffectViewModel(_tree, Item("candycane"));
        await _demo.ShowEffectAsync(new EffectChoice("candycane", new Dictionary<string, int> { ["arms"] = 4 }));
        await _demo.ChangeSettingsAsync(new Dictionary<string, string> { ["brightness"] = "20", ["name"] = "Ялинка" });
        await _tree.RefreshAsync();
        Assert.Equal((20.0, "Ялинка"), (_tree.Brightness, _tree.Name));
        Assert.Equal(4, page.Params.First(p => p.Key == "arms").Value);
        Assert.Empty(_wire.Effects);
    }

    [Fact]
    public async Task A_map_is_loaded_once_and_again_when_it_is_new()
    {
        LedMap map = LedMap.Guess(120, 4).With([], id: 99);
        await _tree.RefreshAsync();
        await _demo.SendMapAsync(new LedMap(map.Leds.ToArray(), 0.31f, 0.02f, 0.05f, MapView.AllSides, 99));
        await _tree.RefreshAsync();
        Assert.Equal((99u, false), (_tree.Picture.Map.Id, _tree.NeedsScan));
        LedMap before = _tree.Picture.Map;
        await _tree.RefreshAsync();
        Assert.Same(before, _tree.Picture.Map);
    }

    [Fact]
    public async Task A_tree_with_a_new_address_is_found_again()
    {
        await _tree.RefreshAsync();
        _wire.IsCut = true;
        await _tree.RefreshAsync();
        Assert.False(_tree.IsOffline);    // one lost answer is no reason to worry

        _reachable["192.168.1.77"] = new Wire(_demo, "192.168.1.77");
        _reachable["192.168.1.78"] = new Wire(new DemoController(50), "192.168.1.78", "0123456789ab");
        _network.Announced.Add(new FoundController("0123456789ab", "Another", "192.168.1.78"));
        _network.Announced.Add(new FoundController(null, "Unknown", "192.168.1.77"));
        await _tree.RefreshAsync();
        Assert.Equal("192.168.1.77", _tree.Tree.Address);
        Assert.Equal("192.168.1.77", _store.Trees[0].Address);
        await _tree.RefreshAsync();
        Assert.True(_tree.IsOnline);
    }

    [Fact]
    public async Task A_change_that_fails_is_reported()
    {
        await _tree.RefreshAsync();
        _wire.IsCut = true;
        _tree.Brightness = 80;
        await Until(() => _tree.HasProblem);
        Assert.StartsWith("The controller does not answer", _tree.Problem);
    }

    [Fact]
    public async Task Settings_are_shown_and_changed()
    {
        await _tree.RefreshAsync();
        using var page = new SettingsViewModel(_tree);
        Assert.Equal(("120", "10000", 1, "GRB"), (page.Leds, page.SupplyMa, page.Order, page.Orders[page.Order]));
        page.SetNumber("supplyMa", "99999");    // more than the highest value
        page.SetNumber("windings", "many");
        page.Order = 0;
        page.Timer = true;
        page.TimerOn = new TimeSpan(17, 30, 0);
        page.RotateIndex = 4;
        page.Blend = 2.04;
        page.Rename("  Our tree ");
        page.Rename(" ");
        Assert.Equal(("20000", "10", 0, "5 min", "2.0 s"), (page.SupplyMa, page.Windings, page.Order, page.RotateChoices[page.RotateIndex], page.BlendLabel));
        await Until(() => _wire.Settings.Any(s => s.ContainsKey("name")));
        await Task.Delay(50);
        ControllerSettings stored = await _demo.GetSettingsAsync();
        Assert.Equal((20000, 0, 1, 1050, 300, 2000, "Our tree"),
            (stored["supplyMa"], stored["order"], stored["timer"], stored["timerOn"], stored["rotateS"], stored["blendMs"], stored.Name));
        Assert.Contains("Home", page.WifiState);

        // The controller stores 48 bytes, and a Cyrillic letter takes two.
        page.Rename(new string('я', 30));
        await Until(() => _wire.Settings[^1].GetValueOrDefault("name") == new string('я', 24));
    }
}
