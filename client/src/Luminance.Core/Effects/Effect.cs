using Luminance.Core.Films;
using Luminance.Core.Mapping;

namespace Luminance.Core.Effects;

public enum ParamKind
{
    /// <summary>A number; <see cref="EffectParam.Extra"/> is the unit ("/10" for tenths).</summary>
    Range,

    /// <summary>One of the words in <see cref="EffectParam.Extra"/>, separated by |.</summary>
    Choice,

    /// <summary>0xRRGGBB.</summary>
    Color,

    /// <summary>Number of a palette.</summary>
    Palette,
}

/// <summary>One slider, switch or colour field of an effect. All values are whole numbers.</summary>
public sealed record EffectParam(string Key, string Name, ParamKind Kind, int Lowest, int Highest, int Initial, string Extra = "")
{
    public int Limit(int value) => Math.Clamp(value, Lowest, Highest);
}

/// <summary>Everything an effect needs to know about the picture it is drawing.</summary>
/// <param name="T">Effect clock in seconds, from 0 to <see cref="Effect.ClockWrap"/>.</param>
/// <param name="Seed">Differs from one run to the next.</param>
/// <param name="Param">Values in the order of <see cref="Effect.Params"/>.</param>
/// <param name="Text">For the running text.</param>
/// <param name="Film">The user's own picture; without one its place stays ground.</param>
internal sealed record FrameInfo(float T, uint Seed, LedMap Map, int[] Param, string Text, Film? Film)
{
    public float PerRadius { get; } = 1f / Map.BaseRadius;
    public float Percent(int index) => Param[index] * 0.01f;
    public LightColor Color(int index) => LightColor.FromHex(Param[index]);
    public Palette Palette(int index) => Effects.Palette.All[Param[index]];
}

/// <summary>
/// One picture of an effect: the constructor works out what is the same for the whole tree,
/// <see cref="At"/> the colour of one LED from its position.
/// </summary>
internal abstract class Scene
{
    public abstract LightColor At(in LedPosition p);
}

/// <summary>
/// The effects of the controller (tree/effects.h in the firmware), drawn in exactly the same way for the
/// preview. shared/effects.txt holds colours of every effect; the tests of both sides compare with it.
/// </summary>
public sealed class Effect
{
    /// <summary>The effect clock starts again after this many seconds; no effect shows it.</summary>
    public const double ClockWrap = 4096;

    private readonly Func<FrameInfo, Scene> _prepare;

    internal Effect(string key, string name, string group, int dims, Func<FrameInfo, Scene> prepare, params EffectParam[] parameters)
    {
        Key = key;
        Name = name;
        Group = group;
        Dims = dims;
        Params = parameters;
        _prepare = prepare;
    }

    public string Key { get; }
    public string Name { get; }

    /// <summary>Heading in the lists.</summary>
    public string Group { get; }

    /// <summary>The least a map must offer (<see cref="MapView"/>); below that it is a rough guess.</summary>
    public int Dims { get; }
    public IReadOnlyList<EffectParam> Params { get; }

    public int[] InitialValues() => [.. Params.Select(p => p.Initial)];

    /// <summary>
    /// How fast the effect clock runs: 1 is one second per second. This is what the speed
    /// slider does, so moving it never makes a pattern jump.
    /// </summary>
    public float ClockRate(ReadOnlySpan<int> values)
    {
        for (int i = 0; i < Params.Count; ++i)
        {
            if (Params[i].Key == "speed") return values[i] * 0.01f;
        }
        return 1f;
    }

    /// <summary>One picture at full brightness, a colour for each LED of the map.</summary>
    /// <param name="t">Effect clock in seconds.</param>
    public void Draw(LedMap map, float t, uint seed, int[] values, string text, Film? film, Span<LightColor> colors)
    {
        Scene scene = _prepare(new FrameInfo(t, seed, map, values, text, film));
        ReadOnlySpan<LedPosition> leds = map.Leds;
        for (int i = 0; i < leds.Length; ++i)
        {
            colors[i] = (leds[i].Flags & LedFlags.Off) != 0 ? LightColor.Black : scene.At(leds[i]);
        }
    }

    /// <summary>In the order of their numbers, which are stored as a setting.</summary>
    public static IReadOnlyList<Effect> All { get; } = EffectList.Create();

    public static Effect? ByKey(string key) => All.FirstOrDefault(e => e.Key == key);
}
