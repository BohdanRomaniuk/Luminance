using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Core.Films;
using Luminance.Device;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Effects;

/// <summary>What a finger does with the sheet.</summary>
public enum SketchTool
{
    /// <summary>Colours single points. That is less than the LEDs of most trees can show.</summary>
    Pen,

    /// <summary>Three points wide.</summary>
    Brush,
    Fill,

    /// <summary>As wide as the pen that was used last.</summary>
    Eraser,

    /// <summary>Shifts the picture.</summary>
    Move,
}

public sealed class ToolItem(SketchTool tool, string name) : ChoiceItem((int)tool, name)
{
    public SketchTool Tool { get; } = tool;

    /// <summary>File name of its picture.</summary>
    public string Icon { get; } = $"{tool.ToString().ToLowerInvariant()}.png";
}

/// <summary>The page on which a picture of the user's own is drawn. The tree follows the finger.</summary>
public sealed partial class SketchViewModel : PageViewModel
{
    private const int ShownSeconds = 60;    // the tree returns to its effect when nothing is heard from here any more
    private static readonly TimeSpan Renewal = TimeSpan.FromSeconds(20);
    private const double Shortest = 0.05, Longest = 5;    // seconds at the ends of the slider

    private readonly TreeViewModel _tree;
    private readonly EffectItem _effect;
    private readonly LatestOnly _sender;
    private readonly int? _slot;
    private (int X, int Y) _start, _last;
    private bool _touching, _saved, _shown, _timing;
    private int _penWidth = 3;
    private (byte[] File, Func<byte[], Artwork?> Decode)? _imported;

    /// <param name="slot">Place of the picture in the controller; null for a new one, which gets the first free place.</param>
    /// <param name="film">What is there already, or null.</param>
    public SketchViewModel(TreeViewModel tree, EffectItem effect, int? slot, Film? film)
    {
        (_tree, _effect, _slot) = (tree, effect, slot);
        _sender = new LatestOnly(e => Problem = Explain(e));
        Sketch = film is null ? new Sketch() : new Sketch(film);
        Preview = new TreePicture { Map = tree.Picture.Map };
        Tools =
        [
            new(SketchTool.Brush, Text.Of("Broad pen")), new(SketchTool.Pen, Text.Of("Fine pen")), new(SketchTool.Fill, Text.Of("Fill")),
            new(SketchTool.Eraser, Text.Of("Eraser")), new(SketchTool.Move, Text.Of("Shift")),
        ];
        Choose(Tools[0]);
        Follow();
    }

    /// <summary>What is drawn so far.</summary>
    public Sketch Sketch { get; }

    /// <summary>The sheet looks different now.</summary>
    public event Action? Changed;

    /// <summary>The tree with the picture on it.</summary>
    public TreePicture Preview { get; }

    public IReadOnlyList<ToolItem> Tools { get; }
    public SketchTool Tool => Tools.First(t => t.IsChosen).Tool;

    /// <summary>Colour of the pens, 0xRRGGBB.</summary>
    [ObservableProperty]
    public partial int Rgb { get; set; } = 0xFFFFFF;

    /// <summary>Whether the field for choosing any colour is visible.</summary>
    [ObservableProperty]
    public partial bool IsColorOpen { get; set; }

    /// <summary>Whether the tree itself shows what is being drawn.</summary>
    [ObservableProperty]
    public partial bool IsOnTree { get; set; } = true;

    /// <summary>Whether there is something to store.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasChanges { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    public partial bool CanUndo { get; private set; }

    public string FrameLabel => Text.Of("Picture {0} of {1}", Sketch.Current + 1, Sketch.Frames.Count);

    /// <summary>Whether this is a film, not a single picture.</summary>
    public bool HasFrames => Sketch.Frames.Count > 1;

    private double Seconds => Sketch.Frame.Milliseconds / 1000.0;

    /// <summary>How long the present picture is shown.</summary>
    public string SecondsLabel => Text.Of("{0} s", Seconds.ToString("0.0#", CultureInfo.CurrentCulture));

    /// <summary>The same for a slider, from 0 to 1. Short times get more room on it than long ones.</summary>
    public double Time
    {
        get => Math.Clamp(Math.Log(Seconds / Shortest) / Math.Log(Longest / Shortest), 0, 1);
        set
        {
            if (Math.Abs(value - Time) < 0.002) return;    // a slider repeats what it is told
            double seconds = Shortest * Math.Pow(Longest / Shortest, value), step = seconds < 1 ? 0.05 : 0.1;
            int milliseconds = (int)Math.Round(1000 * step * Math.Round(seconds / step));
            if (milliseconds == Sketch.Frame.Milliseconds) return;
            if (!_timing) Begin();    // all movements of the slider together are one step
            _timing = true;
            Sketch.SetTime(milliseconds);
            Follow();
        }
    }

    /// <summary>Whether the background of the photo that was taken over last can be left out or put back.</summary>
    [ObservableProperty]
    public partial bool HasPhoto { get; private set; }

    [ObservableProperty]
    public partial bool LeavesOutBackground { get; set; } = true;

    // ---- the finger ----

    [RelayCommand]
    private void Choose(ToolItem tool)
    {
        foreach (ToolItem item in Tools) item.IsChosen = item == tool;
        if (tool.Tool is SketchTool.Pen or SketchTool.Brush) _penWidth = tool.Tool == SketchTool.Pen ? 1 : 3;
        OnPropertyChanged(nameof(Tool));
    }

    [RelayCommand]
    private void ToggleColor() => IsColorOpen = !IsColorOpen;

    partial void OnRgbChanged(int value)
    {
        // Whoever chooses a colour wants to draw with it.
        if (Tool is SketchTool.Eraser or SketchTool.Move) Choose(Tools.First(t => t.Tool == (_penWidth == 1 ? SketchTool.Pen : SketchTool.Brush)));
    }

    /// <summary>A finger touches a point of the sheet.</summary>
    public void Press(int x, int y)
    {
        Begin();
        _touching = true;
        _start = _last = (x, y);
        if (Tool == SketchTool.Fill) Sketch.Fill(x, y, Rgb);
        else if (Tool != SketchTool.Move) Stroke(x, y);
        Follow();
    }

    /// <summary>It has moved on to others.</summary>
    /// <param name="path">One after another, the present one at the end.</param>
    public void Drag(params ReadOnlySpan<(int X, int Y)> path)
    {
        if (!_touching || Tool == SketchTool.Fill) return;
        bool moved = false;
        foreach ((int x, int y) in path)
        {
            if ((x, y) == _last) continue;
            if (Tool == SketchTool.Move) Sketch.Shift(x - _start.X, y - _start.Y);
            else Stroke(x, y);
            _last = (x, y);
            moved = true;
        }
        if (moved) Follow();
    }

    public void Release() => _touching = false;

    /// <summary>It was no stroke after all, for instance because a second finger has come.</summary>
    public void Cancel()
    {
        if (!_touching) return;
        _touching = false;
        Undo();
    }

    private void Stroke(int x, int y) => Sketch.Line(_last.X, _last.Y, x, y, Tool == SketchTool.Eraser ? Sketch.Empty : Rgb, _penWidth);

    // ---- the pictures of a film ----

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        Sketch.Undo();
        _timing = false;
        Follow();
    }

    [RelayCommand]
    private void Clear() => Step(Sketch.Clear);

    [RelayCommand]
    private void Next() => Go(1);

    [RelayCommand]
    private void Previous() => Go(-1);

    private void Go(int step)
    {
        Sketch.Current = (Sketch.Current + step + Sketch.Frames.Count) % Sketch.Frames.Count;
        _timing = false;
        Look();
    }

    [RelayCommand]
    private void AddFrame()
    {
        if (Sketch.Frames.Count >= Sketch.MostFrames) Problem = Text.Of("The film is as long as it can be.");
        else Step(Sketch.AddFrame);
    }

    [RelayCommand]
    private void RemoveFrame() => Step(Sketch.RemoveFrame);

    /// <summary>Shows all pictures as long as the present one.</summary>
    [RelayCommand]
    private void SameTime() => Step(() => Sketch.SetTime(Sketch.Frame.Milliseconds, all: true));

    private void Step(Action change)
    {
        Begin();
        change();
        Follow();
    }

    private void Begin()
    {
        Sketch.Begin();
        (_timing, _saved, Problem) = (false, false, null);
    }

    // ---- photos ----

    /// <summary>Puts a photo or an animated GIF in the place of what is drawn.</summary>
    /// <param name="choose">Lets the user choose a file and reads it; null if nothing was chosen.</param>
    /// <param name="decode">Reads the pictures that are no GIF; null if it cannot. It is called on another thread.</param>
    public async Task ImportAsync(Func<Task<byte[]?>> choose, Func<byte[], Artwork?> decode)
    {
        byte[]? file;
        try
        {
            file = await choose();
        }
        catch (Exception)
        {
            // Every phone, and every app that keeps photos, has its own ways to fail here.
            Problem = Text.Of("The phone could not open this picture. If it is only stored online, the phone needs the internet for it.");
            return;
        }
        if (file is null) return;
        _imported = (file, decode);
        await TakePhotoAsync();
    }

    partial void OnLeavesOutBackgroundChanged(bool value)
    {
        if (_imported is not null) _ = TakePhotoAsync();
    }

    private async Task TakePhotoAsync()
    {
        (byte[] file, Func<byte[], Artwork?> decode) = _imported!.Value;
        bool cutOut = LeavesOutBackground;
        IsBusy = true;
        try
        {
            Film film = await Task.Run(() => GifReader.IsGif(file)
                ? FilmMaker.Make(GifReader.Read(file), cutOut: cutOut)
                : FilmMaker.Make(decode(file) ?? throw new InvalidDataException("No picture."), cutOut: cutOut));
            Step(() => Sketch.Load(film));
            HasPhoto = true;
        }
        catch (InvalidDataException)
        {
            Problem = Text.Of("This file is no picture that can be read.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ---- the tree ----

    // The page shows another picture of the film, or the same one after a change.
    private void Look()
    {
        Changed?.Invoke();
        OnPropertyChanged(nameof(FrameLabel));
        OnPropertyChanged(nameof(HasFrames));
        OnPropertyChanged(nameof(SecondsLabel));
        OnPropertyChanged(nameof(Time));
    }

    // Everything that follows from a change of the sheet.
    private void Follow()
    {
        Look();
        CanUndo = Sketch.CanUndo;
        HasChanges = Sketch.CanUndo && !Sketch.IsEmpty && !_saved;
        Preview.Play(_effect.State, "", Sketch.ToFilm());
        ShowOnTree();
    }

    partial void OnIsOnTreeChanged(bool value) => ShowOnTree();

    private void ShowOnTree()
    {
        if (IsOnTree && Sketch.CanUndo && !Sketch.IsEmpty)
        {
            _shown = true;
            _sender.Send(() => _tree.Controller.ShowDrawingAsync(Sketch.ToFilm(), ShownSeconds));    // as it is when its turn comes
        }
        else
        {
            EndOnTree();
        }
    }

    private void EndOnTree()
    {
        if (!_shown) return;
        _shown = false;
        _sender.Send(() => _tree.Controller.ShowTestAsync(TestPicture.None));
    }

    /// <summary>Keeps the picture on the tree until it is cancelled: as long as the page is visible.</summary>
    public async Task WatchAsync(CancellationToken cancel)
    {
        ShowOnTree();
        Task tree = _tree.WatchAsync(cancel);
        try
        {
            while (true)
            {
                await Task.Delay(Renewal, cancel);
                if (_tree.IsOnline) ShowOnTree();
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            EndOnTree();
            await tree;
        }
    }

    /// <summary>Stores the picture in the controller and lets the tree show it.</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))]
    private async Task SaveAsync()
    {
        if ((_slot ?? _tree.Films.FreePlace) is not { } slot)
        {
            Problem = Text.Of("All places for pictures are taken. Delete one of them first.");
            return;
        }
        EndOnTree();
        Film film = Sketch.ToFilm();
        if (!await TryAsync(() => _tree.KeepFilmAsync(_effect, slot, film))) return;
        _saved = true;
        HasChanges = false;
    }
}
