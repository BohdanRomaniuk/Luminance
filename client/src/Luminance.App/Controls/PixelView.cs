namespace Luminance.App.Controls;

public enum TouchPhase
{
    /// <summary>The first finger, or a finger more or less than before.</summary>
    Down,
    Move,
    Up,

    /// <summary>The page has taken over the finger, for instance to scroll.</summary>
    Cancelled,
}

/// <param name="First">Place of the first finger in units of the layout.</param>
/// <param name="Second">Of the second one, if there is one.</param>
/// <param name="Before">Where the first finger has been since the last report: the phone looks for it more often than it
/// draws the page.</param>
public readonly record struct PixelTouch(TouchPhase Phase, Point First, Point? Second = null, IReadOnlyList<Point>? Before = null);

public enum TouchUse
{
    None,

    /// <summary>Only movements to the side; up and down scroll the page.</summary>
    Sideways,
    All,
}

/// <summary>
/// Shows pictures the application paints itself, pixel by pixel, and passes on the fingers that touch it. The
/// operating system only enlarges the picture and puts it on the screen.
/// </summary>
public abstract class PixelView : View
{
    public static readonly BindableProperty IsAnimatedProperty = BindableProperty.Create(nameof(IsAnimated), typeof(bool), typeof(PixelView), false);

    /// <summary>Whether a new picture is painted again and again, about 30 times a second.</summary>
    public bool IsAnimated
    {
        get => (bool)GetValue(IsAnimatedProperty);
        set => SetValue(IsAnimatedProperty, value);
    }

    /// <summary>Points of the picture for a unit of the layout. A phone has two to four, but soft light needs less.</summary>
    protected internal virtual double Detail => 1;

    protected internal virtual TouchUse Touches => TouchUse.None;

    /// <summary>Paints a picture: red, green, blue and opacity for each point, row by row.</summary>
    /// <returns>Empty if the last picture is still right.</returns>
    protected internal abstract ReadOnlySpan<byte> Paint(int width, int height);

    protected internal virtual void OnTouch(PixelTouch touch)
    {
    }

    /// <summary>Asks for a new picture.</summary>
    protected void Refresh() => Handler?.Invoke(nameof(Refresh));

    protected static void RefreshOn(BindableObject view, object oldValue, object newValue) => ((PixelView)view).Refresh();
}
