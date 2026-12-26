using System.Diagnostics;
using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Core.Mapping;
using Luminance.Core.Preview;
using Luminance.Device;
using Effect = Luminance.Core.Effects.Effect;

namespace Luminance.App.Controls;

/// <summary>A small tree that shows an effect. It stands still unless it is animated.</summary>
public sealed class EffectThumbnail : PixelView
{
    private static readonly LedMap Map = LedMap.Guess(130, 9);
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly TimeSpan Moment = TimeSpan.FromSeconds(3.3);    // at which every effect shows something

    public static readonly BindableProperty StateProperty =
        BindableProperty.Create(nameof(State), typeof(EffectState), typeof(EffectThumbnail), null, propertyChanged: OnStateChanged);

    public static readonly BindableProperty FilmProperty =
        BindableProperty.Create(nameof(Film), typeof(Film), typeof(EffectThumbnail), null, propertyChanged: OnStateChanged);

    private readonly TreePainter _painter = new() { Background = new LightColor(21, 28, 34) };
    private readonly TreeProjection _projection = new();
    private readonly LightColor[] _colors = new LightColor[Map.Count];
    private EffectPlayer? _player;

    /// <summary>The effect with its present values.</summary>
    public EffectState? State
    {
        get => (EffectState?)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>For the effect that shows a picture of the user's own.</summary>
    public Film? Film
    {
        get => (Film?)GetValue(FilmProperty);
        set => SetValue(FilmProperty, value);
    }

    private static void OnStateChanged(BindableObject view, object oldValue, object newValue)
    {
        var thumbnail = (EffectThumbnail)view;
        if (thumbnail.State is { } state && Effect.ByKey(state.Key) is { } effect)
        {
            if (thumbnail._player?.Effect != effect) thumbnail._player = new EffectPlayer(effect) { Text = "2026" };
            thumbnail._player.Film = thumbnail.Film;
            foreach (ParamState p in state.Params) thumbnail._player.Set(p.Key, p.Value);
        }
        else
        {
            thumbnail._player = null;
        }
        thumbnail.Refresh();
    }

    protected internal override ReadOnlySpan<byte> Paint(int width, int height)
    {
        if (_player is not { } player) return default;
        if (IsAnimated)
        {
            player.Draw(Map, Clock.Elapsed, _colors);
        }
        else
        {
            var still = new EffectPlayer(player.Effect) { Text = player.Text, Film = player.Film };
            player.Values.CopyTo(still.Values, 0);
            still.Draw(Map, TimeSpan.Zero, _colors);
            still.Draw(Map, Moment, _colors);
        }
        _projection.Set(Map, width, height, turn: 0f, tilt: 0.02f);
        _painter.Paint(Map, _projection, _colors);
        return _painter.Pixels;
    }
}
