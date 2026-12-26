using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Effects;

/// <summary>The page with the sliders of an effect.</summary>
public sealed partial class EffectViewModel : ObservableObject, IDisposable
{
    private const int LongestText = 95;    // bytes the controller stores

    private readonly EffectItem _item;
    private bool _following;

    public EffectViewModel(TreeViewModel tree, EffectItem item)
    {
        Tree = tree;
        _item = item;
        Params = [.. item.State.Params.Select(p => item.IsFilm && p.Key == EffectItem.FilmKey
            ? new FilmParam(p, tree.Films, Change)
            : ParamViewModel.For(p, tree.Catalogue?.Palettes ?? [], Change))];
        _following = true;
        Message = tree.Catalogue?.Text ?? "";
        IsFavourite = item.IsFavourite;
        _following = false;
        item.PropertyChanged += OnItemChanged;
    }

    public TreeViewModel Tree { get; }
    public string Name => _item.Name;
    public IReadOnlyList<ParamViewModel> Params { get; }

    /// <summary>The row of the user's own pictures, for the effect that shows them.</summary>
    public FilmParam? Films => Params.OfType<FilmParam>().FirstOrDefault();

    /// <summary>Whether this is the effect that writes.</summary>
    public bool HasText => _item.Key == "text";

    /// <summary>What it writes.</summary>
    [ObservableProperty]
    public partial string Message { get; set; }

    [ObservableProperty]
    public partial bool IsFavourite { get; set; }

    partial void OnMessageChanged(string value)
    {
        if (_following) return;
        string text = value.Cut(LongestText);
        Tree.ChangeText(_item, text);
        if (text != value) SynchronizationContext.Current?.Post(_ => Message = text, null);    // a field that is being typed in ignores it now
    }

    partial void OnIsFavouriteChanged(bool value)
    {
        if (!_following) Tree.ChangeFavourite(_item, value);
    }

    private void Change(string key, int value) => Tree.ChangeEffect(_item, key, value);

    [RelayCommand]
    private void Reset() => Tree.ResetEffect(_item);

    /// <summary>Begins to draw: on a stored picture, on a copy of the example, or on an empty sheet.</summary>
    public SketchViewModel Draw(FilmItem from) => new(Tree, _item, from.Tile == FilmTile.Stored ? from.Slot : null, from.Film);

    /// <summary>Deletes the picture that is chosen.</summary>
    [RelayCommand]
    private async Task DeleteFilmAsync()
    {
        if (Films?.Chosen is { Tile: FilmTile.Stored } item) await Tree.TryDeleteFilmAsync(item.Slot);
    }

    // Changed elsewhere: on the page of the controller, or by "Reset".
    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EffectItem.State)) return;
        foreach (ParamViewModel param in Params)
        {
            if (_item.State.Params.FirstOrDefault(p => p.Key == param.Key) is { } state) param.Follow(state.Value);
        }
    }

    public void Dispose()
    {
        _item.PropertyChanged -= OnItemChanged;
        Films?.Dispose();
    }
}
