using Luminance.Core.Effects;
using Luminance.ViewModels;

namespace Luminance.App.Controls;

/// <summary>Colours that are often wanted, for one touch.</summary>
public sealed class ColorPresets : Grid
{
    private static readonly (int Rgb, string Name)[] All =
    [
        (0xFF9A42, Text.Of("Warm white")), (0xFFFFFF, Text.Of("Cold white")), (0xFF0000, Text.Of("Red")), (0xFF5A00, Text.Of("Orange")),
        (0xFFB400, Text.Of("Gold")), (0x00C814, Text.Of("Green")), (0x00BEAA, Text.Of("Turquoise")), (0x0032FF, Text.Of("Blue")), (0x9600FF, Text.Of("Purple")), (0xFF2878, Text.Of("Pink")),
    ];

    public static readonly BindableProperty RgbProperty = BindableProperty.Create(nameof(Rgb), typeof(int), typeof(ColorPresets), 0, BindingMode.TwoWay);

    public ColorPresets()
    {
        for (int i = 0; i < All.Length; ++i)
        {
            ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            (int rgb, string name) = All[i];
            var spot = new Border
            {
                BackgroundColor = LedColorConverter.Of(LightColor.FromHex(rgb)), StrokeThickness = 0, HeightRequest = 26, WidthRequest = 26,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(), HorizontalOptions = LayoutOptions.Center, InputTransparent = true,
            };
            // Larger than the spot, so that a finger finds it.
            var field = new ContentView { Content = spot, HeightRequest = 44 };
            SemanticProperties.SetDescription(field, name);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => Rgb = rgb;
            field.GestureRecognizers.Add(tap);
            this.Add(field, i);
        }
    }

    public int Rgb
    {
        get => (int)GetValue(RgbProperty);
        set => SetValue(RgbProperty, value);
    }
}
