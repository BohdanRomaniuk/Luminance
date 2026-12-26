using Luminance.Core.Films;
using Luminance.Core.Mapping;

namespace Luminance.Core.Effects;

/// <summary>
/// Plays an effect picture after picture. It keeps the effect clock, which the speed slider makes
/// run faster, slower or backwards without a jump in the pattern.
/// </summary>
public sealed class EffectPlayer
{
    private double _clock;
    private TimeSpan? _last;

    public EffectPlayer(Effect effect, uint seed = 1)
    {
        Effect = effect;
        Values = effect.InitialValues();
        Seed = seed;
    }

    public Effect Effect { get; }

    /// <summary>In the order of <see cref="Effect.Params"/>.</summary>
    public int[] Values { get; }
    public string Text { get; set; } = "";

    /// <summary>The user's own picture, for the effect that shows it.</summary>
    public Film? Film { get; set; }
    public uint Seed { get; }

    /// <summary>A value by the key of its parameter; 0 if the effect has no such parameter.</summary>
    public int this[string key]
    {
        get
        {
            for (int i = 0; i < Values.Length; ++i)
            {
                if (Effect.Params[i].Key == key) return Values[i];
            }
            return 0;
        }
    }

    /// <summary>Sets a value by the key of its parameter; held within its limits. Unknown keys are ignored.</summary>
    public void Set(string key, int value)
    {
        for (int i = 0; i < Values.Length; ++i)
        {
            if (Effect.Params[i].Key == key) Values[i] = Effect.Params[i].Limit(value);
        }
    }

    /// <summary>The picture for a moment.</summary>
    /// <param name="now">On any clock that runs evenly.</param>
    public void Draw(LedMap map, TimeSpan now, Span<LightColor> colors)
    {
        double passed = (now - (_last ?? now)).TotalSeconds;
        _last = now;
        _clock += passed * Effect.ClockRate(Values);
        _clock -= Effect.ClockWrap * Math.Floor(_clock / Effect.ClockWrap);
        Effect.Draw(map, (float)_clock, Seed, Values, Text, Film, colors);
    }
}
