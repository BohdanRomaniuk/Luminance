using System.Diagnostics;
using Luminance.Core.Preview;
using Luminance.ViewModels.Effects;

namespace Luminance.App.Controls;

/// <summary>The glowing tree. A finger turns it.</summary>
public sealed class TreePreview : PixelView
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    public static readonly BindableProperty PictureProperty =
        BindableProperty.Create(nameof(Picture), typeof(TreePicture), typeof(TreePreview), null, propertyChanged: RefreshOn);

    private readonly TreePainter _painter = new();
    private readonly TreeProjection _projection = new();
    private float _turn, _turnAtDown;
    private double _downX;

    public TreePicture? Picture
    {
        get => (TreePicture?)GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    protected internal override TouchUse Touches => TouchUse.Sideways;

    protected internal override ReadOnlySpan<byte> Paint(int width, int height)
    {
        if (Picture is not { } picture) return default;
        _projection.Set(picture.Map, width, height, _turn, tilt: 0.02f);
        _painter.Paint(picture.Map, _projection, picture.Draw(Clock.Elapsed));
        return _painter.Pixels;
    }

    protected internal override void OnTouch(PixelTouch touch)
    {
        if (touch.Phase == TouchPhase.Down) (_downX, _turnAtDown) = (touch.First.X, _turn);
        if (touch.Phase != TouchPhase.Move) return;
        // The branches in front follow the finger.
        _turn = _turnAtDown - (float)(touch.First.X - _downX) / (MathF.Tau * 0.3f * _projection.Scale);
        if (!IsAnimated) Refresh();
    }
}
