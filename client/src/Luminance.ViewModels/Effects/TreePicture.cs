using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Core.Mapping;
using Luminance.Device;

namespace Luminance.ViewModels.Effects;

/// <summary>
/// The tree as the preview shows it. The phone calculates the effect itself, exactly as the controller
/// does, so the picture runs smoothly and nothing has to be sent.
/// </summary>
public sealed class TreePicture
{
    private LightColor[] _colors = [];

    public LedMap Map { get; set; } = LedMap.Guess(150, 9);
    public bool IsOn { get; set; } = true;

    /// <summary>Null for an effect this application does not know.</summary>
    public EffectPlayer? Player { get; private set; }

    /// <param name="film">For the effect that shows a picture of the user's own.</param>
    public void Play(EffectState? effect, string text, Film? film)
    {
        if (effect is null || Effect.ByKey(effect.Key) is not { } known)
        {
            Player = null;
            return;
        }
        if (Player?.Effect != known) Player = new EffectPlayer(known, seed: (uint)Random.Shared.Next());
        (Player.Text, Player.Film) = (text, film);
        foreach (ParamState p in effect.Params) Player.Set(p.Key, p.Value);
    }

    /// <summary>The colours of all LEDs of the map at a moment.</summary>
    public ReadOnlySpan<LightColor> Draw(TimeSpan now)
    {
        LedMap map = Map;
        if (_colors.Length != map.Count) _colors = new LightColor[map.Count];
        if (IsOn && Player is { } player) player.Draw(map, now, _colors);
        else Array.Clear(_colors);
        return _colors;
    }
}
