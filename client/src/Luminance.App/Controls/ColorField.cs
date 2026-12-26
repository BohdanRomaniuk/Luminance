using Luminance.Core.Effects;
using Luminance.Core.Preview;

namespace Luminance.App.Controls;

/// <summary>
/// Chooses a colour with a finger: the hue from left to right, white at the top, the full colour below, and in a strip at the
/// bottom the brightness. The colours look here as they do on the LEDs.
/// </summary>
public sealed class ColorField : PixelView
{
    private const double StripHeight = 34, Gap = 10;

    public static readonly BindableProperty RgbProperty =
        BindableProperty.Create(nameof(Rgb), typeof(int), typeof(ColorField), 0, BindingMode.TwoWay, propertyChanged: OnRgbChanged);

    private byte[] _ground = [], _pixels = [];
    private (int Width, int Height, float Hue, float Strength) _groundOf;
    private float _hue, _strength = 1f, _brightness = 1f;
    private bool _onStrip, _choosing;

    /// <summary>0xRRGGBB, as the LEDs get it.</summary>
    public int Rgb
    {
        get => (int)GetValue(RgbProperty);
        set => SetValue(RgbProperty, value);
    }

    protected internal override TouchUse Touches => TouchUse.All;

    private static void OnRgbChanged(BindableObject view, object oldValue, object newValue)
    {
        var field = (ColorField)view;
        if (!field._choosing)
        {
            // Black and white keep the hue that was chosen before.
            (float hue, float strength, float brightness) = ScreenColor.ToHue(LightColor.FromHex((int)newValue));
            if (strength > 0f) field._hue = hue;
            if (brightness > 0f) field._strength = strength;
            field._brightness = brightness;
        }
        field.Refresh();
    }

    protected internal override void OnTouch(PixelTouch touch)
    {
        if (touch.Phase is TouchPhase.Up or TouchPhase.Cancelled || Width <= 0) return;
        double fieldHeight = Height - StripHeight - Gap;
        if (touch.Phase == TouchPhase.Down) _onStrip = touch.First.Y > fieldHeight + Gap / 2;
        float x = (float)Math.Clamp(touch.First.X / Width, 0, 1);
        if (_onStrip) _brightness = Math.Max(x, 0.02f);
        else
        {
            _hue = Math.Min(x, 0.999f);
            _strength = (float)Math.Clamp(touch.First.Y / fieldHeight, 0, 1);
            _brightness = Math.Max(_brightness, 0.02f);
        }
        _choosing = true;
        Rgb = ScreenColor.ToHex(ScreenColor.FromHue(_hue, _strength, _brightness));
        _choosing = false;
        Refresh();
    }

    protected internal override ReadOnlySpan<byte> Paint(int width, int height)
    {
        int fieldHeight = Math.Max(height - (int)(StripHeight + Gap), 1), strip = Math.Min(fieldHeight + (int)Gap, height - 1);
        if (_pixels.Length != 4 * width * height)
        {
            _pixels = new byte[4 * width * height];
            _ground = new byte[4 * width * height];
        }
        if (_groundOf != (width, height, _hue, _strength))
        {
            for (int x = 0; x < width; ++x)
            {
                float at = (x + 0.5f) / width;
                for (int y = 0; y < fieldHeight; ++y) Put(_ground, width, x, y, ScreenColor.Of(ScreenColor.FromHue(at, (y + 0.5f) / fieldHeight, 1f)));
                LightColor c = ScreenColor.Of(ScreenColor.FromHue(_hue, _strength, at));
                for (int y = strip; y < height; ++y) Put(_ground, width, x, y, c);
            }
            _groundOf = (width, height, _hue, _strength);
        }
        _ground.CopyTo(_pixels, 0);
        Mark(width, height, _hue * width, _strength * fieldHeight, 0, fieldHeight, ScreenColor.Of(ScreenColor.FromHue(_hue, _strength, 1f)));
        Mark(width, height, _brightness * width, (strip + height) / 2f, strip, height, ScreenColor.Of(ScreenColor.FromHue(_hue, _strength, _brightness)));
        return _pixels;
    }

    // A white ring, inside it the colour.
    private void Mark(int width, int height, float atX, float atY, int top, int bottom, LightColor inside)
    {
        const float outer = 13f, inner = 10f;
        atX = Math.Clamp(atX, outer, Math.Max(width - outer, outer));
        atY = Math.Clamp(atY, top + outer, Math.Max(bottom - outer, top + outer));
        for (int y = Math.Max((int)(atY - outer), 0); y < Math.Min(atY + outer + 1f, height); ++y)
        {
            for (int x = Math.Max((int)(atX - outer), 0); x < Math.Min(atX + outer + 1f, width); ++x)
            {
                float away = MathF.Sqrt((x - atX) * (x - atX) + (y - atY) * (y - atY));
                float ring = Math.Clamp(outer - away, 0f, 1f), middle = Math.Clamp(inner - away, 0f, 1f);
                int i = 4 * (y * width + x);
                var below = new LightColor(_pixels[i], _pixels[i + 1], _pixels[i + 2]);
                if (ring > 0f) Put(_pixels, width, x, y, LightColor.Mix(LightColor.Mix(below, new LightColor(255, 255, 255), ring), inside, middle));
            }
        }
    }

    private static void Put(byte[] pixels, int width, int x, int y, LightColor c)
    {
        int i = 4 * (y * width + x);
        (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)c.R, (byte)c.G, (byte)c.B, 255);
    }
}
