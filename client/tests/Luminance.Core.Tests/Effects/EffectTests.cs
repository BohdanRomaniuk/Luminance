using System.Globalization;
using Luminance.Core.Effects;
using Luminance.Core.Films;
using Luminance.Core.Mapping;

namespace Luminance.Core.Tests.Effects;

public class EffectTests
{
    private const string Text = "Різдво ♥ 2027!";
    private static readonly LedMap Map = LedMap.FromFile(File.ReadAllBytes("shared/effects.lmap"));

    private static string[] Lines => File.ReadAllLines("shared/effects.txt").Where(l => l.Length > 0 && l[0] != '#').ToArray();

    public static TheoryData<string> Keys => [.. Effect.All.Select(e => e.Key), "band"];

    /// <summary>
    /// The preview shows what the tree shows: the file was written by the firmware's own code.
    /// </summary>
    [Theory, MemberData(nameof(Keys))]
    public void PreviewShowsTheSameColoursAsTheController(string key)
    {
        string[] lines = Lines.Where(l => l.StartsWith(key + " ")).ToArray();
        Assert.True(lines.Length >= 6);
        var colors = new LightColor[Map.Count];
        foreach (string line in lines)
        {
            string[] halves = line.Split(" : ", 2);
            string[] head = halves[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            float t = float.Parse(head[1], CultureInfo.InvariantCulture);
            if (key == "band")
            {
                for (int i = 0; i < Map.Count; ++i) colors[i] = TestBand.At(t, Map, Map[i]);
            }
            else
            {
                int[] values = [.. head[3].Split(',').Select(int.Parse)];
                Effect.ByKey(key)!.Draw(Map, t, uint.Parse(head[2]), values, Text, Film.Sample, colors);
            }

            string[] expected = halves[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal((Map.Count + 8) / 9, expected.Length);
            for (int i = 0; i < expected.Length; ++i)
            {
                float[] rgb = [.. expected[i].Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture))];
                LightColor c = colors[i * 9];
                float difference = MathF.Max(MathF.Abs(c.R - rgb[0]), MathF.Max(MathF.Abs(c.G - rgb[1]), MathF.Abs(c.B - rgb[2])));
                Assert.True(difference <= 0.1f, $"{halves[0]}, LED {i * 9}: {c} instead of {expected[i]}");
            }
        }
    }

    [Fact]
    public void StartingValuesAreThoseOfTheController()
    {
        // The first line of every effect in the file was drawn with them.
        foreach (Effect effect in Effect.All)
        {
            string line = Lines.First(l => l.StartsWith(effect.Key + " "));
            Assert.Equal(string.Join(',', effect.InitialValues()), line.Split(' ')[3]);
        }
    }

    /// <summary>The app does not have the user's picture yet: its place shows the ground, nothing fails.</summary>
    [Fact]
    public void APictureThatIsNotThereYetIsOnlyGround()
    {
        Effect film = Effect.ByKey("film")!;
        int[] values = film.InitialValues();
        values[2] = 0x102030;
        var colors = new LightColor[Map.Count];
        film.Draw(Map, 1, 1, values, "", null, colors);
        for (int i = 0; i < Map.Count; ++i)
        {
            bool dark = (Map[i].Flags & (LedFlags.Off | LedFlags.Unknown)) != 0;
            Assert.Equal(dark ? LightColor.Black : LightColor.FromHex(0x102030), colors[i]);
        }
    }

    [Fact]
    public void DrawingFollowsTheMapAndLeavesBrokenLedsDark()
    {
        LedMap map = LedMap.Guess(50, 5);
        map = map.With([new LedPosition(7, 0, 0.5f, 0.1f, LedFlags.Off)], 9);
        var colors = new LightColor[50];
        Effect solid = Effect.ByKey("solid")!;
        solid.Draw(map, 1, 1, solid.InitialValues(), "", null, colors);
        Assert.Equal(LightColor.Black, colors[7]);
        Assert.NotEqual(LightColor.Black, colors[8]);
    }
}
