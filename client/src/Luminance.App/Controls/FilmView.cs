using System.Diagnostics;
using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Core.Preview;

namespace Luminance.App.Controls;

/// <summary>A picture of the user's own as it was drawn, point by point. A film runs.</summary>
public sealed class FilmView : PixelView
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    public static readonly BindableProperty FilmProperty = BindableProperty.Create(nameof(Film), typeof(Film), typeof(FilmView), null, propertyChanged: OnFilmChanged);

    private byte[] _pixels = [];

    public Film? Film
    {
        get => (Film?)GetValue(FilmProperty);
        set => SetValue(FilmProperty, value);
    }

    protected internal override double Detail => 2;

    private static void OnFilmChanged(BindableObject view, object oldValue, object newValue)
    {
        var small = (FilmView)view;
        small.IsAnimated = newValue is Film { Frames.Count: > 1 };
        small.Refresh();
    }

    protected internal override ReadOnlySpan<byte> Paint(int width, int height)
    {
        if (_pixels.Length != 4 * width * height) _pixels = new byte[4 * width * height];
        else Array.Clear(_pixels);
        if (Film is not { } film) return _pixels;

        FilmFrame frame = film.Frames[film.FrameAt(Clock.Elapsed)];
        float scale = Math.Min((float)width / film.Width, (float)height / film.Height), left = (width - scale * film.Width) / 2, top = (height - scale * film.Height) / 2;
        for (int i = 0; i < frame.Points.Length; ++i)
        {
            if (frame.Points[i] == 0) continue;
            LightColor c = ScreenColor.Of(LightColor.FromHex(film.Colors[frame.Points[i] - 1]));
            (int column, int row) = (i % film.Width, i / film.Width);
            for (int y = (int)(top + row * scale); y < (int)(top + (row + 1) * scale); ++y)
            {
                for (int x = (int)(left + column * scale); x < (int)(left + (column + 1) * scale); ++x)
                {
                    int at = 4 * (y * width + x);
                    (_pixels[at], _pixels[at + 1], _pixels[at + 2], _pixels[at + 3]) = ((byte)c.R, (byte)c.G, (byte)c.B, 255);
                }
            }
        }
        return _pixels;
    }
}
