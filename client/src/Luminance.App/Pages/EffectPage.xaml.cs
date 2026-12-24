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
}

/// <summary>How each kind of parameter is shown.</summary>
public sealed class ParamTemplates : DataTemplateSelector
{
    public DataTemplate? Range { get; set; }
    public DataTemplate? Color { get; set; }
    public DataTemplate? Choice { get; set; }
    public DataTemplate? Palette { get; set; }

    protected override DataTemplate OnSelectTemplate(object item, BindableObject container) => item switch
    {
        PaletteParam => Palette!,
        ChoiceParam => Choice!,
        ColorParam => Color!,
        _ => Range!,
    };
}
