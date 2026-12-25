using Luminance.Core.Films;
using static Luminance.Core.Effects.ParamKind;

namespace Luminance.Core.Effects;

/// <summary>Names, sliders and starting values of the effects, in the order of the firmware.</summary>
internal static class EffectList
{
    private const int LastPalette = 14;
    private const string Sides = "front and back|front only|around|all sides";

    private static EffectParam Speed(int initial = 100) => new("speed", "Speed", ParamKind.Range, 10, 300, initial, "%");
    private static EffectParam SpeedBothWays(int initial = 100) => new("speed", "Speed", ParamKind.Range, -300, 300, initial, "%");
    private static EffectParam Range(string key, string name, int lowest, int highest, int initial, string unit = "") =>
        new(key, name, ParamKind.Range, lowest, highest, initial, unit);
    private static EffectParam Percent(string key, string name, int lowest, int highest, int initial) =>
        new(key, name, ParamKind.Range, lowest, highest, initial, "%");
    private static EffectParam Color(string key, string name, int initial) => new(key, name, ParamKind.Color, 0, 0xFFFFFF, initial);
    private static EffectParam Colors(int initial) => new("palette", "Palette", ParamKind.Palette, 0, LastPalette, initial);
    private static EffectParam Choice(string key, string name, string words) =>
        new(key, name, ParamKind.Choice, 0, words.Count(c => c == '|'), 0, words);

    // Numbers of the palettes the effects start with.
    private const int Rainbow = 0, Party = 1, Christmas = 2, Sunset = 5, Northern = 10, Frost = 11, Fire = 12;

    public static Effect[] Create() =>
    [
        new("solid", "One colour", "Colours", 1, f => new Solid(f), Speed(), Color("color", "Colour", 0xFFA550),
            Percent("breath", "Breathing", 0, 100, 0)),
        new("gradient", "Gradient", "Colours", 1, f => new Gradient(f), SpeedBothWays(50), Colors(Sunset),
            Choice("dir", "Direction", "up|around|left to right|inside out"), Percent("spread", "Spread", 10, 300, 60)),
        new("flag", "Flag", "Colours", 1, f => new Flag(f), Speed(), Color("c1", "Top", 0x0040DC),
            Color("c2", "Second", 0xFFAA00), Color("c3", "Third", 0xDC0014), Range("bands", "Stripes", 2, 3, 2),
            Percent("wave", "Waves", 0, 100, 30)),

        new("candycane", "Candy cane", "Turning", 2, f => new CandyCane(f), SpeedBothWays(), Color("c1", "Stripe", 0xFF000C),
            Color("c2", "Ground", 0xFFBE82), Range("arms", "Stripes", 1, 6, 1), Range("turns", "Turns", 0, 80, 28, "/10"),
            Percent("width", "Width", 10, 90, 50), Percent("soft", "Softness", 2, 100, 16)),
        new("spiral", "Rainbow spiral", "Turning", 2, f => new RainbowSpiral(f), SpeedBothWays(), Colors(Rainbow),
            Range("arms", "Arms", 0, 4, 1), Range("turns", "Turns", 0, 80, 12, "/10")),
        new("helix", "Double helix", "Turning", 2, f => new DoubleHelix(f), SpeedBothWays(), Color("c1", "Climbing", 0xFF1400),
            Color("c2", "Sinking", 0x00B428), Color("ground", "Ground", 0x0A0602), Range("arms", "Arms", 1, 4, 1),
            Range("turns", "Turns", 5, 60, 20, "/10"), Percent("width", "Width", 5, 80, 30)),
        new("lighthouse", "Lighthouse", "Turning", 3, f => new Lighthouse(f), SpeedBothWays(), Color("color", "Beam", 0xFFC878),
            Color("ground", "Ground", 0x040A20), Range("beams", "Beams", 1, 4, 1), Percent("tail", "Tail", 5, 95, 45)),

        new("waves", "Colour waves", "Moving", 1, f => new ColorWaves(f), SpeedBothWays(), Colors(Party),
            Range("waves", "Waves", 5, 80, 15, "/10"), Percent("spread", "Colour spread", 0, 300, 60),
            Range("twist", "Turns round the tree", 0, 3, 0)),
        new("wipe", "Colour wipe", "Moving", 1, f => new ColorWipe(f), Speed(), Colors(Rainbow),
            Choice("dir", "Direction", "up|down|left to right|around"), Percent("soft", "Softness", 1, 100, 8)),
        new("rings", "Rising rings", "Moving", 1, f => new RisingRings(f), SpeedBothWays(), Colors(Christmas),
            Range("count", "Rings", 1, 12, 4), Percent("width", "Width", 10, 100, 60), Percent("soft", "Softness", 2, 100, 30)),
        new("ripples", "Ripples", "Moving", 2, f => new Ripples(f), Speed(), Colors(Rainbow),
            Percent("size", "Size", 20, 120, 85), Percent("width", "Width", 2, 30, 9)),
        new("plane", "Sweeping plane", "Moving", 2, f => new SweepingPlane(f), Speed(), Colors(Rainbow),
            Percent("soft", "Softness", 1, 60, 8)),

        new("snowfall", "Snowfall", "Nature", 2, f => new Snowfall(f), Speed(), Color("color", "Flakes", 0xFFEBD2),
            Color("ground", "Ground", 0x040A2E), Range("flakes", "Number of flakes", 4, 32, 24), Percent("size", "Size", 3, 20, 8)),
        new("meteors", "Meteor shower", "Nature", 2, f => new MeteorShower(f), Speed(), Colors(Frost),
            Range("columns", "Columns", 4, 24, 12), Percent("tail", "Tail", 10, 80, 40)),
        new("fire", "Fire", "Nature", 1, f => new Fire(f), Speed(), Colors(Fire),
            Percent("height", "Height of the flames", 30, 150, 90), Range("detail", "Detail", 2, 10, 5)),
        new("aurora", "Aurora", "Nature", 2, f => new Aurora(f), Speed(), Colors(Northern), Range("curtains", "Curtains", 1, 8, 4)),
        new("lava", "Lava", "Nature", 2, f => new Lava(f), Speed(), Colors(Sunset),
            Percent("size", "Size of the patches", 10, 60, 25)),

        new("twinkle", "Twinkle", "Sparkle", 1, f => new Twinkle(f), Speed(), Colors(Christmas),
            Color("ground", "Ground", 0x062008), Percent("density", "Density", 5, 100, 35)),
        new("glitter", "Glitter", "Sparkle", 1, f => new Glitter(f), Speed(), Colors(Sunset), Color("color", "Sparks", 0xFFDCB4),
            Percent("rate", "Density", 1, 50, 10), Percent("ground", "Background", 0, 100, 25)),
        new("fireworks", "Fireworks", "Sparkle", 2, f => new Fireworks(f), Speed(), Colors(Rainbow),
            Percent("size", "Size", 15, 80, 45)),

        new("picture", "Picture", "Pictures", 2, f => new Picture(f), Speed(),
            Choice("picture", "Picture", "heart|star|snowflake|tree|smiley|bell"), Color("color", "Colour", 0xFF0A14),
            Color("ground", "Ground", 0x080204), Percent("size", "Size", 20, 100, 46), Percent("height", "Height", 0, 100, 27),
            Percent("pulse", "Pulse", 0, 50, 15), Choice("sides", "Seen from", Sides)),
        new("text", "Text", "Pictures", 2, f => new RunningText(f), Speed(), Color("color", "Colour", 0xFFB43C),
            Color("ground", "Ground", 0x080008), Percent("size", "Size", 20, 90, 40), Percent("height", "Height", 0, 100, 26),
            Choice("sides", "Seen from", Sides)),
        new("film", "Own pictures", "Pictures", 2, f => new OwnPicture(f), Speed(), Range("film", "Picture", 0, Film.Slots - 1, 0),
            Color("ground", "Ground", 0x080204), Percent("size", "Size", 20, 100, 46), Percent("height", "Height", 0, 100, 27),
            Percent("soft", "Softness", 0, 100, 50), Choice("sides", "Seen from", Sides)),
    ];
}
