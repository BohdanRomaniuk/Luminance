using System.Runtime.InteropServices;
using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Core.Preview;
using Luminance.ViewModels.Effects;

namespace Luminance.App.Controls;

/// <summary>The sheet on which a picture of the user's own is drawn with a finger. It is always a square.</summary>
public sealed class SketchView : PixelView
{
    private static readonly LightColor Paper = new(20, 27, 33), Line = new(38, 49, 58), Middle = new(66, 82, 94);

    public static readonly BindableProperty ModelProperty =
        BindableProperty.Create(nameof(Model), typeof(SketchViewModel), typeof(SketchView), null, propertyChanged: OnModelChanged);

    private uint[] _pixels = [];
    private bool _severalFingers;

    public SketchViewModel? Model
    {
        get => (SketchViewModel?)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    protected internal override double Detail => 2;
    protected internal override TouchUse Touches => TouchUse.All;

    private static void OnModelChanged(BindableObject view, object oldValue, object newValue)
    {
        var sheet = (SketchView)view;
        if (oldValue is SketchViewModel before) before.Changed -= sheet.Refresh;
        if (newValue is SketchViewModel now) now.Changed += sheet.Refresh;
        sheet.Refresh();
    }

    protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
    {
        double side = Math.Min(Math.Min(widthConstraint, heightConstraint), MaximumHeightRequest);
        base.MeasureOverride(side, side);
        return DesiredSize = new Size(side, side);
    }

    protected internal override ReadOnlySpan<byte> Paint(int width, int height)
    {
        if (Model is not { Sketch: var sketch }) return default;
        if (_pixels.Length != width * height) _pixels = new uint[width * height];
        for (int row = 0; row < sketch.Height; ++row)
        {
            int top = row * height / sketch.Height, bottom = (row + 1) * height / sketch.Height;
            uint below = Pack(row + 1 == sketch.Height / 2 ? Middle : Line);
            Span<uint> first = _pixels.AsSpan(top * width, width);
            for (int column = 0; column < sketch.Width; ++column)
            {
                int left = column * width / sketch.Width, right = (column + 1) * width / sketch.Width, point = sketch[column, row];
                first[left..right].Fill(Pack(point == Sketch.Empty ? Paper : ScreenColor.Of(LightColor.FromHex(point))));
                first[right - 1] = Pack(column + 1 == sketch.Width / 2 ? Middle : Line);
            }
            for (int y = top + 1; y < bottom - 1; ++y) first.CopyTo(_pixels.AsSpan(y * width));
            _pixels.AsSpan((bottom - 1) * width, width).Fill(below);
        }
        return MemoryMarshal.AsBytes(_pixels.AsSpan());
    }

    // Red, green, blue and opacity, one byte after another.
    private static uint Pack(LightColor c) => 0xFF000000 | (uint)c.B << 16 | (uint)c.G << 8 | (uint)c.R;

    protected internal override void OnTouch(PixelTouch touch)
    {
        if (Model is not { Sketch: var sketch } model || Width <= 0) return;
        switch (touch.Phase)
        {
            case TouchPhase.Down when touch.Second is not null:
                _severalFingers = true;
                model.Cancel();
                break;
            case TouchPhase.Down when !_severalFingers:
                (int x, int y) = PointAt(touch.First);
                model.Press(x, y);
                break;
            case TouchPhase.Move when !_severalFingers:
                model.Drag([.. (touch.Before ?? []).Append(touch.First).Select(PointAt)]);
                break;
            case TouchPhase.Up:
                model.Release();
                _severalFingers = false;
                break;
            case TouchPhase.Cancelled:
                model.Cancel();
                _severalFingers = false;
                break;
        }

        (int X, int Y) PointAt(Point place) => ((int)Math.Floor(place.X / Width * sketch.Width), (int)Math.Floor(place.Y / Height * sketch.Height));
    }
}
