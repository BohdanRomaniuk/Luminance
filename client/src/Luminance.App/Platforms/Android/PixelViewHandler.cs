using System.Diagnostics;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Java.Nio;
using Luminance.App.Controls;
using Microsoft.Maui.Handlers;
using Paint = Android.Graphics.Paint;
using Point = Microsoft.Maui.Graphics.Point;
using Rect = Android.Graphics.Rect;

namespace Luminance.App;

/// <summary>Puts the pictures of a <see cref="PixelView"/> on the screen.</summary>
internal sealed class PixelViewHandler() : ViewHandler<PixelView, PixelSurface>(Properties, Commands)
{
    private static readonly PropertyMapper<PixelView, PixelViewHandler> Properties = new(ViewMapper)
    {
        [nameof(PixelView.IsAnimated)] = (handler, _) => handler.PlatformView.Invalidate(),
    };

    private static readonly CommandMapper<PixelView, PixelViewHandler> Commands = new(ViewCommandMapper)
    {
        ["Refresh"] = (handler, _, _) => handler.PlatformView.Invalidate(),
    };

    protected override PixelSurface CreatePlatformView() => new(Context, VirtualView);

    protected override void DisconnectHandler(PixelSurface platformView)
    {
        platformView.Release();
        base.DisconnectHandler(platformView);
    }
}

internal sealed class PixelSurface(Context context, PixelView view) : Android.Views.View(context)
{
    private const int FrameMs = 33;

    private readonly float _density = context.Resources!.DisplayMetrics!.Density;
    private readonly float _slop = ViewConfiguration.Get(context)!.ScaledTouchSlop;
    private readonly Paint _paint = new() { FilterBitmap = true };
    private Bitmap? _bitmap;
    private ByteBuffer? _buffer;
    private (float X, float Y) _down;
    private bool _held;

    protected override unsafe void OnDraw(Canvas canvas)
    {
        long start = Stopwatch.GetTimestamp();
        int width = Math.Max((int)(Width / _density * view.Detail), 1), height = Math.Max((int)(Height / _density * view.Detail), 1);
        ReadOnlySpan<byte> pixels = view.Paint(width, height);
        if (!pixels.IsEmpty)
        {
            if (_bitmap is null || _bitmap.Width != width || _bitmap.Height != height)
            {
                Release();
                _bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
                _buffer = ByteBuffer.AllocateDirect(4 * width * height)!;
            }
            pixels.CopyTo(new Span<byte>((void*)_buffer!.GetDirectBufferAddress(), 4 * width * height));
            _buffer.Rewind();
            _bitmap.CopyPixelsFromBuffer(_buffer);
        }
        if (_bitmap is not null)
        {
            using var area = new Rect(0, 0, Width, Height);
            canvas.DrawBitmap(_bitmap, null, area, _paint);
        }
        if (view.IsAnimated) PostInvalidateDelayed(Math.Max(FrameMs - (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds, 5));
    }

    public void Release()
    {
        _bitmap?.Dispose();
        _buffer?.Dispose();
        _bitmap = null;
        _buffer = null;
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || view.Touches == TouchUse.None) return base.OnTouchEvent(e);
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _down = (e.GetX(), e.GetY());
                _held = view.Touches == TouchUse.All;
                if (_held) Parent?.RequestDisallowInterceptTouchEvent(true);
                Report(TouchPhase.Down, e);
                break;
            case MotionEventActions.Move:
                (float dx, float dy) = (Math.Abs(e.GetX() - _down.X), Math.Abs(e.GetY() - _down.Y));
                if (!_held && dx > _slop && dx > dy)
                {
                    _held = true;
                    Parent?.RequestDisallowInterceptTouchEvent(true);
                    Report(TouchPhase.Down, e);
                }
                if (_held) Report(TouchPhase.Move, e);
                break;
            case MotionEventActions.PointerDown:
                Report(TouchPhase.Down, e);
                break;
            case MotionEventActions.PointerUp:
                Report(TouchPhase.Down, e, without: e.ActionIndex);
                break;
            case MotionEventActions.Up:
                Report(TouchPhase.Up, e);
                break;
            case MotionEventActions.Cancel:
                Report(TouchPhase.Cancelled, e);
                break;
        }
        return true;
    }

    private void Report(TouchPhase phase, MotionEvent e, int without = -1)
    {
        Point? first = null, second = null;
        for (int i = 0; i < e.PointerCount; ++i)
        {
            if (i == without) continue;
            var place = new Point(e.GetX(i) / _density, e.GetY(i) / _density);
            if (first is null) first = place;
            else second ??= place;
        }
        IReadOnlyList<Point>? before = phase != TouchPhase.Move || e.HistorySize == 0
            ? null
            : [.. Enumerable.Range(0, e.HistorySize).Select(h => new Point(e.GetHistoricalX(0, h) / _density, e.GetHistoricalY(0, h) / _density))];
        view.OnTouch(new PixelTouch(phase, first ?? default, second, before));
    }
}
