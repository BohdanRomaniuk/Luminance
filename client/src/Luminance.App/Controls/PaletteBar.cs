using Luminance.Core.Effects;
using Luminance.Core.Preview;

namespace Luminance.App.Controls;

/// <summary>The colours of a palette side by side.</summary>
public sealed class PaletteBar : PixelView
{
    public static readonly BindableProperty StopsProperty =
        BindableProperty.Create(nameof(Stops), typeof(IReadOnlyList<LightColor>), typeof(PaletteBar), null, propertyChanged: RefreshOn);

    private byte[] _pixels = [];

    public IReadOnlyList<LightColor>? Stops
    {
        get => (IReadOnlyList<LightColor>?)GetValue(StopsProperty);
        set => SetValue(StopsProperty, value);
    }

    protected internal override ReadOnlySpan<byte> Paint(int width, int height)
    {
        if (Stops is not { Count: > 1 } stops) return default;
        if (_pixels.Length != 4 * width * height) _pixels = new byte[4 * width * height];
        for (int x = 0; x < width; ++x)
        {
            float at = (stops.Count - 1) * (x + 0.5f) / width;
            int i = Math.Min((int)at, stops.Count - 2);
            LightColor c = ScreenColor.Of(LightColor.Mix(stops[i], stops[i + 1], at - i));
            (_pixels[4 * x], _pixels[4 * x + 1], _pixels[4 * x + 2], _pixels[4 * x + 3]) = ((byte)c.R, (byte)c.G, (byte)c.B, 255);
        }
        for (int y = 1; y < height; ++y) Array.Copy(_pixels, 0, _pixels, 4 * width * y, 4 * width);
        return _pixels;
    }
}
