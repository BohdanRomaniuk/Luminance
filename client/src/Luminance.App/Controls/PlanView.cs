using Luminance.Core.Effects;
using Luminance.Core.Mapping;
using Luminance.Core.Preview;
using Luminance.ViewModels.Scans;

namespace Luminance.App.Controls;

/// <summary>
/// The places of all LEDs. One finger turns the tree or touches an LED, two enlarge and shift it. While an LED is
/// being moved, it goes where the finger is instead.
/// </summary>
public sealed class PlanView : PixelView
{
    private const float Reach = 28;          // how far a finger may miss an LED, in units of the layout
    private const double Slop = 8;           // smaller movements are a touch

    private static readonly LightColor Guessed = new(148, 163, 173);

    public static readonly BindableProperty MapProperty = BindableProperty.Create(nameof(Map), typeof(LedMap), typeof(PlanView), null, propertyChanged: RefreshOn);
    public static readonly BindableProperty SelectedProperty = BindableProperty.Create(nameof(Selected), typeof(int?), typeof(PlanView), null, propertyChanged: OnSelectedChanged);

    private readonly TreePainter _painter = new();
    private readonly TreeProjection _projection = new();
    private LightColor[] _colors = [];
    private float _turn, _tilt = 0.02f, _zoom = 1f, _shiftX, _shiftY;
    private (float Turn, float Tilt, float Zoom, float ShiftX, float ShiftY, PixelTouch Touch) _down;
    private bool _moved, _wasTwo;

    public LedMap? Map
    {
        get => (LedMap?)GetValue(MapProperty);
        set => SetValue(MapProperty, value);
    }

    public int? Selected
    {
        get => (int?)GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Whether the finger moves the chosen LED instead of the tree.</summary>
    public bool IsMoving { get; set; }

    /// <summary>An LED was touched, or none.</summary>
    public event Action<int?>? Touched;

    /// <summary>The chosen LED was moved to another place.</summary>
    public event Action<LedPosition>? Placed;

    protected internal override double Detail => 1.6;
    protected internal override TouchUse Touches => TouchUse.All;

    private static void OnSelectedChanged(BindableObject view, object oldValue, object newValue)
    {
        var plan = (PlanView)view;
        plan.BringIntoSight();
        plan.Refresh();
    }

    /// <summary>Turns the tree until the chosen LED is in front.</summary>
    private void BringIntoSight()
    {
        if (Map is not { } map || Selected is not { } led || led >= map.Count || _projection.Width <= 1f) return;
        TreeProjection.Spot spot = _projection.Project(map[led]);
        if (spot.Near >= 1f && spot.X > 0 && spot.Y > 0 && spot.X < _projection.Width && spot.Y < _projection.Height) return;
        _turn = map[led].Turn;
        (_shiftX, _shiftY) = (0, _zoom > 1f ? Limit(_projection.Scale * (map[led].Height - 0.5f)) : 0);
    }

    protected internal override ReadOnlySpan<byte> Paint(int width, int height)
    {
        if (Map is not { } map) return default;
        if (_colors.Length != map.Count) _colors = new LightColor[map.Count];
        for (int i = 0; i < map.Count; ++i) _colors[i] = map.View == MapView.Guessed ? Guessed : LedKindConverter.ColorOf(LedGroup.KindOf(map[i].Flags));
        _projection.Set(map, width, height, _turn, _tilt, _zoom, _shiftX, _shiftY);
        _painter.PaintPlan(map, _projection, _colors, Selected);
        return _painter.Pixels;
    }

    protected internal override void OnTouch(PixelTouch touch)
    {
        if (Map is not { } map) return;
        switch (touch.Phase)
        {
            case TouchPhase.Down:
                bool begins = !_wasTwo && touch.Second is null;
                _moved = !begins;
                _wasTwo = touch.Second is not null;
                _down = (_turn, _tilt, _zoom, _shiftX, _shiftY, touch);
                break;
            case TouchPhase.Move when touch.Second is { } second && _down.Touch.Second is { } secondDown:
                Enlarge(touch.First, second, _down.Touch.First, secondDown);
                break;
            case TouchPhase.Move:
                double dx = touch.First.X - _down.Touch.First.X, dy = touch.First.Y - _down.Touch.First.Y;
                if (!_moved && Math.Abs(dx) + Math.Abs(dy) < Slop) break;
                _moved = true;
                if (IsMoving && Selected is { } dragged) Place(map[dragged], touch.First);
                else
                {
                    _turn = _down.Turn - (float)(dx * Detail) / (MathF.Tau * 0.3f * _projection.Scale);
                    if (_zoom > 1f) _shiftY = Limit(_down.ShiftY + (float)(dy * Detail));
                    else _tilt = Math.Clamp(_down.Tilt + (float)dy * 0.0006f, -0.05f, 0.15f);
                }
                break;
            case TouchPhase.Up:
                if (!_moved)
                {
                    if (IsMoving && Selected is { } led) Place(map[led], touch.First);
                    else Touched?.Invoke(_projection.Find(map, (float)(touch.First.X * Detail), (float)(touch.First.Y * Detail), (float)(Reach * Detail)));
                }
                _wasTwo = false;
                break;
            default:
                _wasTwo = false;
                break;
        }
        Refresh();
    }

    private void Place(LedPosition led, Point finger) => Placed?.Invoke(_projection.Move(led, (float)(finger.X * Detail), (float)(finger.Y * Detail)));

    // What was between the fingers stays between them.
    private void Enlarge(Point first, Point second, Point firstDown, Point secondDown)
    {
        double before = Math.Max(firstDown.Distance(secondDown), 20);
        _zoom = Math.Clamp(_down.Zoom * (float)(first.Distance(second) / before), 1f, 6f);
        float factor = _zoom / _down.Zoom;
        (float fromX, float fromY) = Middle(firstDown, secondDown);
        (float toX, float toY) = Middle(first, second);
        _shiftX = _zoom > 1f ? Limit(toX - factor * (fromX - _down.ShiftX)) : 0f;
        _shiftY = _zoom > 1f ? Limit(toY - factor * (fromY - _down.ShiftY)) : 0f;
        _tilt = 0.02f;
    }

    /// <summary>Middle between two fingers, from the middle of the picture.</summary>
    private (float X, float Y) Middle(Point a, Point b) =>
        ((float)((a.X + b.X) / 2 * Detail) - _projection.Width / 2, (float)((a.Y + b.Y) / 2 * Detail) - _projection.Height / 2);

    private float Limit(float shift)
    {
        float most = 0.5f * (_zoom - 1f) * _projection.Height + 0.1f * _projection.Height;
        return Math.Clamp(shift, -most, most);
    }
}
