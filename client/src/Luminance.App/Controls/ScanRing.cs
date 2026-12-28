namespace Luminance.App.Controls;

/// <summary>
/// The tree seen from above, and round it where photos were taken, where the next ones are wanted, and where the phone is.
/// The front of the tree is at the bottom, where the viewer stands.
/// </summary>
public sealed class ScanRing : GraphicsView, IDrawable
{
    public static readonly BindableProperty PlacesProperty = BindableProperty.Create(nameof(Places), typeof(IReadOnlyList<float>), typeof(ScanRing), null, propertyChanged: Redraw);
    public static readonly BindableProperty TargetProperty = BindableProperty.Create(nameof(Target), typeof(float?), typeof(ScanRing), null, propertyChanged: Redraw);
    public static readonly BindableProperty HereProperty = BindableProperty.Create(nameof(Here), typeof(float?), typeof(ScanRing), null, propertyChanged: Redraw);

    private static readonly Color Line = Color.FromArgb("#3A4853"), Tree = Color.FromArgb("#1D4A36"), Done = Color.FromArgb("#5BD18B"), Wanted = Color.FromArgb("#FFB43C"), Phone = Color.FromArgb("#EAF0F3");

    public ScanRing() => Drawable = this;

    /// <summary>In turns to the right, 0 in front.</summary>
    public IReadOnlyList<float>? Places
    {
        get => (IReadOnlyList<float>?)GetValue(PlacesProperty);
        set => SetValue(PlacesProperty, value);
    }

    public float? Target
    {
        get => (float?)GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    public float? Here
    {
        get => (float?)GetValue(HereProperty);
        set => SetValue(HereProperty, value);
    }

    private static void Redraw(BindableObject view, object oldValue, object newValue) => ((ScanRing)view).Invalidate();

    public void Draw(ICanvas canvas, RectF area)
    {
        float middleX = area.Center.X, middleY = area.Center.Y, radius = Math.Min(area.Width, area.Height) / 2 - 9;
        canvas.Antialias = true;
        canvas.FillColor = Tree;
        canvas.FillCircle(middleX, middleY, 0.42f * radius);
        canvas.StrokeColor = Line;
        canvas.StrokeSize = 2;
        canvas.DrawCircle(middleX, middleY, radius);
        if (Target is { } target)
        {
            canvas.StrokeColor = Wanted;
            canvas.StrokeSize = 3;
            PointF p = At(target, radius);
            canvas.DrawCircle(p.X, p.Y, 6.5f);
        }
        canvas.FillColor = Done;
        foreach (float place in Places ?? [])
        {
            PointF p = At(place, radius);
            canvas.FillCircle(p.X, p.Y, 6);
        }
        if (Here is { } here)
        {
            // An arrow that points at the tree.
            PointF tip = At(here, 0.62f * radius), left = At(here - 0.03f, 0.86f * radius), right = At(here + 0.03f, 0.86f * radius);
            var arrow = new PathF(tip);
            arrow.LineTo(left);
            arrow.LineTo(right);
            arrow.Close();
            canvas.FillColor = Phone;
            canvas.FillPath(arrow);
        }

        PointF At(float turn, float away) => new(middleX + away * MathF.Sin(MathF.Tau * turn), middleY + away * MathF.Cos(MathF.Tau * turn));
    }
}
