using Luminance.ViewModels;
using Luminance.ViewModels.Effects;

namespace Luminance.App.Pages;

/// <summary>Everything that can be changed about an effect, with the tree above it.</summary>
public partial class EffectPage : WatchingPage
{
    private readonly EffectViewModel _model;

    public EffectPage(EffectViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
    }

    protected override async Task WatchAsync(CancellationToken cancel)
    {
        Preview.IsAnimated = true;
        try
        {
            await _model.Tree.WatchAsync(cancel);
        }
        finally
        {
            Preview.IsAnimated = false;
        }
    }

    protected override void OnClosed() => _model.Dispose();

    private void OnChoiceTapped(object? sender, TappedEventArgs e)
    {
        var item = (ChoiceItem)((BindableObject)sender!).BindingContext;
        _model.Params.OfType<ChoiceParam>().FirstOrDefault(p => p.Items.Contains(item))?.ChooseCommand.Execute(item);
    }

    private async void OnFilmTapped(object? sender, TappedEventArgs e)
    {
        var item = (FilmItem)((BindableObject)sender!).BindingContext;
        if (item.IsNew) await DrawAsync(item);
        else _model.Films?.ChooseCommand.Execute(item);
    }

    private async void OnChangeFilmClicked(object? sender, EventArgs e)
    {
        if (_model.Films?.Chosen is { Film: not null } item) await DrawAsync(item);
    }

    private async Task DrawAsync(FilmItem item)
    {
        if (Navigation.NavigationStack.LastOrDefault() == this) await Navigation.PushAsync(new SketchPage(_model.Draw(item)));
    }

    private async void OnDeleteFilmClicked(object? sender, EventArgs e)
    {
        if (await DisplayAlertAsync(Text.Of("Delete this picture?"), Text.Of("It is removed from the controller and cannot be brought back."), Text.Of("Delete"), Text.Of("Cancel")))
        {
            await _model.DeleteFilmCommand.ExecuteAsync(null);
        }
    }
}

/// <summary>How each kind of parameter is shown.</summary>
public sealed class ParamTemplates : DataTemplateSelector
{
    public DataTemplate? Range { get; set; }
    public DataTemplate? Color { get; set; }
    public DataTemplate? Choice { get; set; }
    public DataTemplate? Palette { get; set; }
    public DataTemplate? Films { get; set; }

    protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => item switch
    {
        FilmParam => Films!,
        PaletteParam => Palette!,
        ChoiceParam => Choice!,
        ColorParam => Color!,
        _ => Range!,
    };
}
