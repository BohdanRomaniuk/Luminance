using Luminance.Core.Effects;
using Luminance.ViewModels;

namespace Luminance.App.Controls;

/// <summary>Colours that are often wanted, for one touch.</summary>
public sealed class ColorPresets : Grid
{
    private static readonly (int Rgb, string Name) Black = (0x000000, Text.Of("Black"));

    private static readonly (int Rgb, string Name)[] Lit =
    [
        (0xFF9A42, Text.Of("Warm white")), (0xFFFFFF, Text.Of("Cold white")), (0xFF0000, Text.Of("Red")), (0xFF5A00, Text.Of("Orange")),
        (0xFFB400, Text.Of("Gold")), (0x00C814, Text.Of("Green")), (0x00BEAA, Text.Of("Turquoise")), (0x0032FF, Text.Of("Blue")), (0x9600FF, Text.Of("Purple")), (0xFF2878, Text.Of("Pink")),
    ];

    public static readonly BindableProperty RgbProperty = BindableProperty.Create(nameof(Rgb), typeof(int), typeof(ColorPresets), 0, BindingMode.TwoWay);

    public ColorPresets()
    {
        foreach ((int rgb, string name) in Lit) Add(rgb, name);
    }

    /// <summary>Whether black is offered as well. An effect has no use for it, but a drawing has: an eye is dark.</summary>
    public bool HasBlack
    {
        get => ColumnDefinitions.Count > Lit.Length;
        set
        {
            if (value && !HasBlack) Add(Black.Rgb, Black.Name);
        }
    }

    private void Add(int rgb, string name)
    {
        ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var spot = new Border
        {
            BackgroundColor = LedColorConverter.Of(LightColor.FromHex(rgb)), Stroke = Color.FromArgb("#5F6E79"), StrokeThickness = rgb == 0 ? 1 : 0, HeightRequest = 26, WidthRequest = 26,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(), HorizontalOptions = LayoutOptions.Center, InputTransparent = true,
        };
        // Larger than the spot, so that a finger finds it.
        var field = new ContentView { Content = spot, HeightRequest = 44 };
        SemanticProperties.SetDescription(field, name);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => Rgb = rgb;
        field.GestureRecognizers.Add(tap);
        this.Add(field, ColumnDefinitions.Count - 1);
    }

    public int Rgb
    {
        get => (int)GetValue(RgbProperty);
        set => SetValue(RgbProperty, value);
    }
}
