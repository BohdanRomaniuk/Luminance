using System.Globalization;
using Luminance.Core.Code;

namespace Luminance.Core.Tests.Code;

/// <summary>
/// Compares the colour code with results of the program it was designed and measured with. After a
/// change of the table the photos of earlier scans (<c>Luminance.Lab replay</c>) could no longer be read.
/// </summary>
public class VectorTests
{
    private const string Letters = "RGB";

    private static IEnumerable<string[]> Lines(string kind) =>
        File.ReadLines("Code/vectors.txt").Select(l => l.Split(' ')).Where(p => p[0] == kind);

    private static sbyte[] Symbols(string text) => [.. text.Select(c => (sbyte)Letters.IndexOf(c))];

    private static float[] Numbers(string text) => [.. text.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture))];

    private static uint Fnv1a(uint[] table)
    {
        uint hash = 0x811C9DC5;
        foreach (uint word in table)
        {
            for (int i = 0; i < 4; ++i) hash = unchecked((hash ^ ((word >> (8 * i)) & 255)) * 0x01000193);
        }
        return hash;
    }

    [Fact]
    public void TablesHaveTheirChecksums()
    {
        Assert.All(Lines("table"), p => Assert.Equal(Convert.ToUInt32(p[2], 16), Fnv1a(GolayCode.Table(int.Parse(p[1])))));
    }

    [Fact]
    public void WordsAndPicturesAreInTheRightOrder()
    {
        uint[] table = GolayCode.Table(GolayCode.Words);
        Assert.All(Lines("word"), p =>
        {
            uint word = table[int.Parse(p[1])];
            Assert.Equal(uint.Parse(p[3]), word);
            Assert.Equal(p[2], string.Concat(Enumerable.Range(0, 12).Select(i => Letters[GolayCode.Symbol(word, i)])));
        });
        var series = new ScanSeries(GolayCode.Words);
        Assert.All(Lines("step"), p =>
            Assert.Equal(p[3][0], "DRGB"[(int)series.ColorOf(int.Parse(p[1]), int.Parse(p[2]))]));
    }

    [Fact]
    public void WordsDifferInSixPlaces()
    {
        uint[] table = GolayCode.Table(GolayCode.Words);
        int fewest = table.Length;
        for (int a = 0; a < table.Length; ++a)
        {
            for (int b = a + 1; b < table.Length; ++b)
            {
                int different = Enumerable.Range(0, 12).Count(i => GolayCode.Symbol(table[a], i) != GolayCode.Symbol(table[b], i));
                fewest = Math.Min(fewest, different);
            }
        }
        Assert.Equal(6, fewest);
    }

    [Fact]
    public void DamagedWordsAreReadOrRefused()
    {
        Assert.All(Lines("decode"), p => Assert.Equal(int.Parse(p[3]), GolayCode.Decode(Symbols(p[2]), GolayCode.Table(int.Parse(p[1])))));
    }

    [Fact]
    public void AnExchangedColourOrderGivesNoNumbers()
    {
        Assert.All(Lines("swap"), p =>
        {
            uint[] table = GolayCode.Table(int.Parse(p[1]));
            int[] read = [.. table.Select(w => GolayCode.Decode(
                Symbols(string.Concat(Enumerable.Range(0, 12).Select(i => p[2][GolayCode.Symbol(w, i)]))), table))];
            Assert.All(read, r => Assert.Equal(-1, r));
        });
    }

    [Fact]
    public void ColoursOfTheCameraAreLearntAndRead()
    {
        Assert.All(Lines("common"), p =>
        {
            float[][] spots = [.. Numbers(p[1]).Chunk(SpotColors.Values)];
            float[] expected = Numbers(p[2]);
            SpotColors.Shares[] common = SpotColors.Common(spots);
            for (int k = 0; k < 3; ++k)
            {
                Assert.Equal(expected[3 * k], common[k].R, 1e-6);
                Assert.Equal(expected[3 * k + 1], common[k].G, 1e-6);
                Assert.Equal(expected[3 * k + 2], common[k].B, 1e-6);
            }
        });
        Assert.All(Lines("read"), p =>
        {
            SpotColors.Shares[] common = [.. Numbers(p[1]).Chunk(3).Select(c => new SpotColors.Shares(c[0], c[1], c[2]))];
            var symbols = new sbyte[12];
            SpotColors.Read(Numbers(p[2]), common, symbols);
            Assert.Equal(p[3], string.Concat(symbols.Select(s => s < 0 ? '?' : Letters[s])));
        });
    }

    [Fact]
    public void PicturesArePackedAsTheControllerExpects()
    {
        var series = new ScanSeries(10);
        for (int picture = 0; picture < ScanSeries.Pictures; ++picture)
        {
            byte[] bits = series.Bits(picture);
            Assert.Equal(3, bits.Length);
            for (int led = 0; led < 10; ++led)
                Assert.Equal((int)series.ColorOf(led, picture), (bits[led / 4] >> (led % 4 * 2)) & 3);
        }
        Assert.Equal([0, 0, 0], series.Bits(0));
        Assert.Equal([0x55, 0x55, 0x05], series.Bits(1));
    }
}
