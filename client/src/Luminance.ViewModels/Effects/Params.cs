using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Device;

namespace Luminance.ViewModels.Effects;

/// <summary>A parameter of an effect as the page shows it.</summary>
/// <param name="changed">Is told the new value when the user has moved something.</param>
public abstract partial class ParamViewModel(ParamState state, Action<string, int> changed) : ObservableObject
{
    private bool _following;

    protected ParamState State { get; } = state;
    public string Key => State.Key;
    public string Name { get; } = Text.Of(state.Name);

    /// <summary>The value the controller knows.</summary>
    public int Value { get; private set; } = state.Value;

    /// <summary>Takes over a value from the controller, without sending it back.</summary>
    public void Follow(int value)
    {
        if (value == Value) return;
        _following = true;
        Value = value;
        OnValueChanged();
        _following = false;
    }

    protected void Change(int value)
    {
        value = Math.Clamp(value, State.Min, State.Max);
        if (_following || value == Value) return;
        Value = value;
        OnValueChanged();
        changed(Key, value);
    }

    protected abstract void OnValueChanged();

    public static ParamViewModel For(ParamState state, IReadOnlyList<PaletteState> palettes, Action<string, int> changed) => state.Kind switch
    {
        ParamKind.Choice => new ChoiceParam(state, changed),
        ParamKind.Color => new ColorParam(state, changed),
        ParamKind.Palette => new PaletteParam(state, palettes, changed),
        _ => new RangeParam(state, changed),
    };
}

/// <summary>A slider.</summary>
public sealed class RangeParam(ParamState state, Action<string, int> changed) : ParamViewModel(state, changed)
{
    public double Lowest => State.Min;
    public double Highest => State.Max;

    public double Position
    {
        get => Value;
        set => Change((int)Math.Round(value));
    }

    /// <summary>The value for reading: "2.8", "100 %".</summary>
    public string Label => State.Unit switch
    {
        "/10" => (Value / 10.0).ToString("0.0", CultureInfo.CurrentCulture),
        null or "" => Value.ToString(CultureInfo.CurrentCulture),
        var unit => $"{Value} {unit}",
    };

    protected override void OnValueChanged()
    {
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(Label));
    }
}

/// <summary>A colour, 0xRRGGBB.</summary>
public sealed partial class ColorParam(ParamState state, Action<string, int> changed) : ParamViewModel(state, changed)
{
    public int Rgb
    {
        get => Value;
        set => Change(value);
    }

    /// <summary>Whether the fields for choosing are visible.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    protected override void OnValueChanged() => OnPropertyChanged(nameof(Rgb));
}

/// <summary>One of the things a parameter offers.</summary>
public partial class ChoiceItem(int number, string name) : ObservableObject
{
    public int Number { get; } = number;
    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool IsChosen { get; set; }
}

/// <summary>One of several words.</summary>
public partial class ChoiceParam : ParamViewModel
{
    public ChoiceParam(ParamState state, Action<string, int> changed) : this(state, (state.Options ?? "").Split('|').Select((o, i) => new ChoiceItem(i, Text.Of(o))), changed)
    {
    }

    private protected ChoiceParam(ParamState state, IEnumerable<ChoiceItem> items, Action<string, int> changed) : base(state, changed)
    {
        Items = [.. items];
        OnValueChanged();
    }

    public IReadOnlyList<ChoiceItem> Items { get; }

    [RelayCommand]
    private void Choose(ChoiceItem item) => Change(item.Number);

    protected sealed override void OnValueChanged()
    {
        foreach (ChoiceItem item in Items) item.IsChosen = item.Number == Value;
    }
}

/// <summary>A set of colours in a list.</summary>
public sealed class PaletteItem(int number, PaletteState state) : ChoiceItem(number, Text.Of(state.Name))
{
    public IReadOnlyList<LightColor> Stops { get; } = state.Stops;
}

/// <summary>One of the palettes.</summary>
public sealed class PaletteParam(ParamState state, IReadOnlyList<PaletteState> palettes, Action<string, int> changed)
    : ChoiceParam(state, palettes.Select((p, i) => new PaletteItem(i, p)), changed);

/// <summary>What a tile in the row of the user's own pictures stands for.</summary>
public enum FilmTile
{
    Stored,

    /// <summary>The snowman that a place without a picture shows.</summary>
    Example,

    /// <summary>No picture yet: touching it begins one.</summary>
    New,
}

/// <summary>A tile in the row of the user's own pictures.</summary>
/// <param name="slot">Place of the picture; -1 if it has none.</param>
public sealed partial class FilmItem(FilmTile tile, int slot, string name) : ObservableObject
{
    public FilmTile Tile { get; } = tile;
    public int Slot { get; } = slot;

    /// <summary>For those who cannot see the picture.</summary>
    public string Name { get; } = name;
    public bool IsNew => Tile == FilmTile.New;

    /// <summary>Null until it has been fetched.</summary>
    [ObservableProperty]
    public partial Film? Film { get; set; }

    [ObservableProperty]
    public partial bool IsChosen { get; set; }
}

/// <summary>Which of the user's own pictures is shown.</summary>
public sealed partial class FilmParam : ParamViewModel, IDisposable
{
    private readonly FilmShelf _shelf;

    public FilmParam(ParamState state, FilmShelf shelf, Action<string, int> changed) : base(state, changed)
    {
        _shelf = shelf;
        _shelf.Changed += Update;
        Update();
    }

    /// <summary>The stored pictures; behind them, as long as there is room, the example and the tile for a new one.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FilmItem> Items { get; private set; } = [];

    public FilmItem? Chosen => Items.FirstOrDefault(i => i.IsChosen);

    /// <summary>Whether the chosen picture is one that is stored, not the example.</summary>
    public bool CanDelete => Chosen?.Tile == FilmTile.Stored;

    public bool IsFull => _shelf.Places > 0 && _shelf.FreePlace is null;

    [RelayCommand]
    private void Choose(FilmItem item)
    {
        if (item.IsNew || item.IsChosen) return;
        Change(item.Tile == FilmTile.Stored ? item.Slot : _shelf.FreePlace ?? Value);
    }

    private void Update()
    {
        List<FilmItem> items = [.. _shelf.Films.Select(f => Tile(FilmTile.Stored, f.Slot, Text.Of("Picture {0}", f.Slot + 1)))];
        if (!IsFull) items.AddRange([Tile(FilmTile.Example, -1, Text.Of("Example")), Tile(FilmTile.New, -1, Text.Of("New picture"))]);
        foreach (FilmItem item in items)
        {
            item.Film = item.Tile switch { FilmTile.Stored => _shelf.At(item.Slot), FilmTile.Example => Film.Sample, _ => null };
        }
        if (!items.SequenceEqual(Items)) Items = items;    // otherwise the tiles stay, only their pictures are new
        OnPropertyChanged(nameof(IsFull));
        OnValueChanged();

        FilmItem Tile(FilmTile tile, int slot, string name) => Items.FirstOrDefault(i => i.Tile == tile && i.Slot == slot) ?? new FilmItem(tile, slot, name);
    }

    protected override void OnValueChanged()
    {
        bool stored = _shelf.Films.Any(f => f.Slot == Value);
        foreach (FilmItem item in Items) item.IsChosen = item.Tile == FilmTile.Stored ? item.Slot == Value : item.Tile == FilmTile.Example && !stored;
        OnPropertyChanged(nameof(Chosen));
        OnPropertyChanged(nameof(CanDelete));
    }

    public void Dispose() => _shelf.Changed -= Update;
}
