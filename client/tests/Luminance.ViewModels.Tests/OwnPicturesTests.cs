using Luminance.Core.Films;
using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.ViewModels.Effects;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Tests;

/// <summary>The user's own pictures: the row of tiles on the page of their effect, and the page on which they are drawn.</summary>
public sealed class OwnPicturesTests
{
    private const int Red = 0xFF0000, Blue = 0x0000FF;

    private readonly DemoController _demo = new(leds: 120);
    private readonly Wire _wire;
    private readonly TreeViewModel _tree;

    public OwnPicturesTests()
    {
        _wire = new Wire(_demo);
        var known = new KnownTree("a1b2c3d4e5f6", "Tree", "luminance-e5f6", "192.168.1.50");
        _tree = new TreeViewModel(known, new KnownTrees(new MemoryStore(known), new FakeNetwork(), _ => _wire.Open()));
    }

    private static Film Dot(int color) => new(1, 1, [color], [new FilmFrame(1000, [1])]);

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 300 && !done(); ++i) await Task.Delay(10);
        Assert.True(done());
    }

    private EffectItem Own => _tree.Groups.SelectMany(g => g.Effects).First(e => e.IsFilm);

    /// <summary>The tree shows the user's own pictures, and its page is open.</summary>
    private async Task<EffectViewModel> OpenAsync(params (int Slot, Film Film)[] stored)
    {
        foreach ((int slot, Film film) in stored) await _demo.SendFilmAsync(slot, film);
        await _demo.ShowEffectAsync(new EffectChoice("film"));
        await _tree.RefreshAsync();
        return new EffectViewModel(_tree, Own);
    }

    private static string Row(EffectViewModel page) =>
        string.Join(" ", page.Films!.Items.Select(i => (i.Tile == FilmTile.Stored ? $"{i.Slot}" : i.Tile.ToString()) + (i.IsChosen ? "*" : "")));

    // ---- the tiles ----

    [Fact]
    public async Task Pictures_are_fetched_once_and_shown_everywhere()
    {
        Film red = Dot(Red), blue = Dot(Blue);
        using EffectViewModel page = await OpenAsync((2, red), (5, blue));
        Assert.Equal("2 5 Example* New", Row(page));    // nothing is stored in place 0
        Assert.Equal(["list", "get 2", "get 5"], _wire.Films);
        Assert.Equal([red.Id, blue.Id, Film.Sample.Id], page.Films!.Items.Take(3).Select(i => i.Film!.Id));
        Assert.Equal((Film.Sample.Id, Film.Sample.Id), (Own.Film!.Id, _tree.Picture.Player!.Film!.Id));

        page.Films.ChooseCommand.Execute(page.Films.Items[1]);
        Assert.Equal("2 5* Example New", Row(page));
        Assert.Equal((blue.Id, blue.Id, true), (Own.Film!.Id, _tree.Picture.Player.Film!.Id, page.Films.CanDelete));
        await Until(() => _wire.Effects.Count == 1);
        Assert.Equal(5, _wire.Effects[0].Values!["film"]);

        // Somebody else exchanges one of them: only this one is fetched.
        await Task.Delay(1700);
        _wire.Films.Clear();
        await _demo.SendFilmAsync(2, Dot(0x00FF00));
        await _tree.RefreshAsync();
        Assert.Equal(["list", "get 2"], _wire.Films);
        await _tree.RefreshAsync();
        Assert.Equal(2, _wire.Films.Count);

        page.ResetCommand.Execute(null);
        Assert.Equal("2 5 Example* New", Row(page));
        Assert.Equal(Film.Sample.Id, _tree.Picture.Player.Film!.Id);
    }

    [Fact]
    public async Task The_example_gives_way_when_every_place_is_taken()
    {
        using EffectViewModel page = await OpenAsync([.. Enumerable.Range(0, Film.Slots).Select(i => (i, Dot(i + 1)))]);
        Assert.Equal("0* 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15", Row(page));
        Assert.True(page.Films!.IsFull);

        await page.DeleteFilmCommand.ExecuteAsync(null);
        Assert.Equal("1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 Example* New", Row(page));
        Assert.Equal((false, false), (page.Films.IsFull, page.Films.CanDelete));
        Assert.Equal(Film.Sample.Id, _tree.Picture.Player!.Film!.Id);
        Assert.Equal(15, (await _demo.GetFilmsAsync()).Films.Count);

        await page.DeleteFilmCommand.ExecuteAsync(null);    // the example cannot be deleted
        Assert.Equal(15, (await _demo.GetFilmsAsync()).Films.Count);
    }

    [Fact]
    public async Task A_picture_that_could_not_be_deleted_stays()
    {
        using EffectViewModel page = await OpenAsync((0, Dot(Red)));
        _wire.IsCut = true;
        await page.DeleteFilmCommand.ExecuteAsync(null);
        Assert.Equal("0* Example New", Row(page));
        Assert.StartsWith("The controller does not answer", _tree.Problem);
    }

    // ---- drawing ----

    [Fact]
    public async Task What_is_drawn_appears_on_the_tree_and_is_stored()
    {
        using EffectViewModel page = await OpenAsync((0, Dot(Red)));
        SketchViewModel sketch = page.Draw(page.Films!.Items.First(i => i.IsNew));
        Assert.Equal((16, 16, false, false), (sketch.Sketch.Width, sketch.Sketch.Height, sketch.HasChanges, sketch.SaveCommand.CanExecute(null)));
        Assert.Empty(_wire.Drawings);

        int painted = 0;
        sketch.Changed += () => ++painted;
        _wire.Slowness = TimeSpan.FromMilliseconds(60);
        sketch.Rgb = Blue;
        sketch.Press(3, 3);
        for (int x = 4; x < 12; ++x) sketch.Drag((x, 3));
        sketch.Release();
        sketch.Drag((12, 12));    // no finger, no line
        Assert.Equal(9, painted);
        Assert.Equal((Blue, Blue, Sketch.Empty), (sketch.Sketch[2, 2], sketch.Sketch[12, 4], sketch.Sketch[14, 3]));
        await Until(() => _wire.Drawings.Count > 0 && _wire.Drawings[^1].Id == sketch.Sketch.ToFilm().Id);
        Assert.InRange(_wire.Drawings.Count, 1, 3);    // the newest is enough
        await Until(() => _demo.GetStatusAsync().Result.Showing == "drawing");
        Assert.Equal(sketch.Sketch.ToFilm().Id, sketch.Preview.Player!.Film!.Id);

        _wire.Slowness = TimeSpan.Zero;
        await sketch.SaveCommand.ExecuteAsync(null);
        Assert.Equal((false, false, null), (sketch.HasChanges, sketch.HasProblem, sketch.Problem));
        Assert.Equal("0 1* Example New", Row(page));
        await Until(() => _demo.GetStatusAsync().Result.Showing == "none");
        Assert.Equal(sketch.Sketch.ToFilm().Id, (await _demo.GetFilmAsync(1))!.Id);
        await Until(() => _wire.Effects.Count == 1);
        Assert.Equal(1, _wire.Effects[0].Values!["film"]);
    }

    [Fact]
    public async Task A_stored_picture_is_changed_in_its_place_and_the_example_in_another()
    {
        using EffectViewModel page = await OpenAsync((0, Dot(Red)), (3, Film.Sample));
        SketchViewModel stored = page.Draw(page.Films!.Items[1]);
        Assert.Equal((Film.Sample.Frames.Count, true, "Picture 1 of 6"), (stored.Sketch.Frames.Count, stored.HasFrames, stored.FrameLabel));
        stored.Press(0, 0);
        stored.Release();
        await stored.SaveCommand.ExecuteAsync(null);
        Assert.Equal("0 3* Example New", Row(page));

        SketchViewModel example = page.Draw(page.Films.Items[2]);
        example.Press(0, 0);
        await example.SaveCommand.ExecuteAsync(null);
        Assert.Equal("0 1* 3 Example New", Row(page));
        Assert.Equal(["put 3", "put 1"], _wire.Films.Where(f => f.StartsWith("put")));
    }

    [Fact]
    public async Task The_tools_do_what_they_say()
    {
        using EffectViewModel page = await OpenAsync();
        SketchViewModel sketch = page.Draw(page.Films!.Items.First(i => i.IsNew));
        ToolItem Tool(SketchTool tool) => sketch.Tools.First(t => t.Tool == tool);
        void Touch(int x, int y, SketchTool? tool = null)
        {
            if (tool is { } t) sketch.ChooseCommand.Execute(Tool(t));
            sketch.Press(x, y);
            sketch.Release();
        }
        int Points() => sketch.Sketch.Frame.Points.Count(p => p != Sketch.Empty);

        sketch.Rgb = Red;
        Touch(5, 5);
        Assert.Equal((SketchTool.Brush, 9), (sketch.Tool, Points()));
        Touch(5, 5, SketchTool.Eraser);    // as wide as the pen before
        Assert.Equal(0, Points());
        Touch(5, 5, SketchTool.Pen);
        Touch(8, 8);
        Assert.Equal(2, Points());
        Touch(5, 5, SketchTool.Eraser);
        Assert.Equal(1, Points());

        sketch.Rgb = Blue;    // whoever chooses a colour wants to draw
        Assert.Equal(SketchTool.Pen, sketch.Tool);
        Touch(0, 0, SketchTool.Fill);
        Assert.Equal((256, Red, Blue), (Points(), sketch.Sketch[8, 8], sketch.Sketch[0, 0]));

        sketch.ChooseCommand.Execute(Tool(SketchTool.Move));
        sketch.Press(8, 8);
        sketch.Drag((10, 12));
        sketch.Drag((9, 12));
        Assert.Equal((Red, Sketch.Empty), (sketch.Sketch[9, 12], sketch.Sketch[0, 0]));
        sketch.Cancel();    // a second finger: nothing has happened
        Assert.Equal((Red, Blue), (sketch.Sketch[8, 8], sketch.Sketch[0, 0]));

        for (int i = 0; i < 6; ++i)
        {
            Assert.True(sketch.UndoCommand.CanExecute(null));
            sketch.UndoCommand.Execute(null);
        }
        Assert.Equal((false, 0, false), (sketch.UndoCommand.CanExecute(null), Points(), sketch.HasChanges));
    }

    [Fact]
    public async Task Several_pictures_make_a_film()
    {
        using EffectViewModel page = await OpenAsync();
        SketchViewModel sketch = page.Draw(page.Films!.Items.First(i => i.IsNew));
        Assert.Equal(("Picture 1 of 1", false, "0.4 s"), (sketch.FrameLabel, sketch.HasFrames, sketch.SecondsLabel));
        sketch.Press(4, 4);
        sketch.Release();
        sketch.AddFrameCommand.Execute(null);
        sketch.Press(9, 9);
        sketch.Release();
        Assert.Equal(("Picture 2 of 2", true), (sketch.FrameLabel, sketch.HasFrames));
        sketch.NextCommand.Execute(null);
        Assert.Equal(("Picture 1 of 2", Sketch.Empty), (sketch.FrameLabel, sketch.Sketch[9, 9]));

        // A slider moves through many values. Together they are one step.
        for (double t = sketch.Time; t < 0.7; t += 0.01) sketch.Time = t;
        Assert.Equal(1.2, sketch.Sketch.Frame.Milliseconds / 1000.0, 0.11);
        sketch.SameTimeCommand.Execute(null);
        Assert.Single(sketch.Sketch.Frames.Select(f => f.Milliseconds).Distinct());
        sketch.UndoCommand.Execute(null);
        sketch.UndoCommand.Execute(null);
        Assert.Equal([400, 400], sketch.Sketch.Frames.Select(f => f.Milliseconds));

        sketch.PreviousCommand.Execute(null);
        sketch.RemoveFrameCommand.Execute(null);
        Assert.Equal(("Picture 1 of 1", false), (sketch.FrameLabel, sketch.HasFrames));
    }

    [Fact]
    public async Task A_stroke_keeps_its_corners_when_the_phone_reports_several_places_at_once()
    {
        using EffectViewModel page = await OpenAsync();
        SketchViewModel sketch = page.Draw(page.Films!.Items.First(i => i.IsNew));
        sketch.ChooseCommand.Execute(sketch.Tools.First(t => t.Tool == SketchTool.Pen));
        int painted = 0;
        sketch.Changed += () => ++painted;
        sketch.Press(2, 2);
        sketch.Drag((9, 2), (9, 2), (9, 7));
        sketch.Drag((9, 7));
        sketch.Release();
        Assert.Equal(2, painted);
        Assert.Equal((0xFFFFFF, Sketch.Empty), (sketch.Sketch[9, 2], sketch.Sketch[6, 5]));    // the corner, not the short way
        sketch.UndoCommand.Execute(null);
        Assert.True(sketch.Sketch.IsEmpty);    // all of it is one step
    }

    [Fact]
    public async Task A_slider_that_repeats_what_it_is_told_changes_nothing()
    {
        var slow = new Film(1, 1, [Red], [new FilmFrame(20_000, [1]), new FilmFrame(20, [1]), new FilmFrame(430, [1])]);
        using EffectViewModel page = await OpenAsync((0, slow));
        SketchViewModel sketch = page.Draw(page.Films!.Items[0]);
        foreach (int expected in new[] { 20_000, 20, 430 })
        {
            sketch.Time = sketch.Time;
            sketch.Time = (float)sketch.Time;
            Assert.Equal(expected, sketch.Sketch.Frame.Milliseconds);
            sketch.NextCommand.Execute(null);
        }
        Assert.False(sketch.CanUndo);
    }

    [Fact]
    public async Task A_photo_becomes_a_picture_with_or_without_its_background()
    {
        using EffectViewModel page = await OpenAsync();
        SketchViewModel sketch = page.Draw(page.Films!.Items.First(i => i.IsNew));
        // A red square on white paper.
        var rgba = new byte[4 * 40 * 40];
        for (int i = 0; i < 1600; ++i)
        {
            bool inside = i % 40 is >= 12 and < 28 && i / 40 is >= 12 and < 28;
            (rgba[4 * i], rgba[4 * i + 1], rgba[4 * i + 2], rgba[4 * i + 3]) = (255, inside ? (byte)0 : (byte)255, inside ? (byte)0 : (byte)255, 255);
        }
        Artwork? Decode(byte[] file) => file.Length == 3 ? new Artwork(40, 40, rgba) : null;

        await sketch.ImportAsync(() => Task.FromResult<byte[]?>(null), Decode);    // nothing was chosen
        Assert.False(sketch.HasPhoto || sketch.HasChanges || sketch.HasProblem);
        await sketch.ImportAsync(Chosen([1, 2, 3]), Decode);
        Assert.True(sketch.HasPhoto && sketch.HasChanges && !sketch.IsBusy);
        Assert.Equal(1, Colors());

        sketch.LeavesOutBackground = false;
        await Until(() => !sketch.IsBusy);
        Assert.InRange(Colors(), 2, 20);

        await sketch.ImportAsync(Chosen([1]), Decode);
        Assert.Equal("This file is no picture that can be read.", sketch.Problem);
        await sketch.ImportAsync(Chosen("GIF89a..."u8.ToArray()), Decode);
        Assert.Equal("This file is no picture that can be read.", sketch.Problem);
        await sketch.ImportAsync(() => throw new FileNotFoundException(), Decode);
        Assert.StartsWith("The phone could not open this picture.", sketch.Problem);
        Assert.InRange(Colors(), 2, 20);    // what was there stays

        int Colors() => sketch.Sketch.ToFilm().Colors.Count;
        static Func<Task<byte[]?>> Chosen(byte[] file) => () => Task.FromResult<byte[]?>(file);
    }

    [Fact]
    public async Task Without_room_a_new_picture_cannot_be_stored()
    {
        using EffectViewModel page = await OpenAsync();
        SketchViewModel sketch = page.Draw(page.Films!.Items.First(i => i.IsNew));
        sketch.Press(4, 4);
        for (int i = 0; i < Film.Slots; ++i) await _demo.SendFilmAsync(i, Dot(i + 1));    // by somebody else in the meantime
        await _tree.RefreshAsync();
        await sketch.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("All places for pictures are taken", sketch.Problem);
        Assert.True(sketch.HasChanges);
    }

    [Fact]
    public async Task What_could_not_be_stored_is_not_lost()
    {
        using EffectViewModel page = await OpenAsync();
        SketchViewModel sketch = page.Draw(page.Films!.Items.First(i => i.IsNew));
        sketch.IsOnTree = false;
        sketch.Press(4, 4);
        Assert.Empty(_wire.Drawings);    // nobody else is to see it yet
        _wire.IsCut = true;
        await sketch.SaveCommand.ExecuteAsync(null);
        Assert.True(sketch.HasProblem && sketch.HasChanges);
        _wire.IsCut = false;
        await sketch.SaveCommand.ExecuteAsync(null);
        Assert.False(sketch.HasProblem || sketch.HasChanges);
        Assert.Single((await _demo.GetFilmsAsync()).Films);
    }

    [Fact]
    public async Task The_tree_returns_to_its_effect_when_the_page_is_left()
    {
        using EffectViewModel page = await OpenAsync();
        SketchViewModel sketch = page.Draw(page.Films!.Items.First(i => i.IsNew));
        using var visible = new CancellationTokenSource();
        Task watching = sketch.WatchAsync(visible.Token);
        sketch.Press(4, 4);
        await Until(() => _demo.GetStatusAsync().Result.Showing == "drawing");
        await visible.CancelAsync();
        await watching;
        await Until(() => _demo.GetStatusAsync().Result.Showing == "none");
    }
}
