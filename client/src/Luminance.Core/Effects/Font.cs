using System.Text;

namespace Luminance.Core.Effects;

/// <summary>Capital letters of 5 x 7 points for the running text (tree/font.h in the firmware).</summary>
internal static class Font
{
    public const int Rows = 7, Columns = 5, Advance = 6;
    private const int MaxColumns = 48 * Advance;

    // The five columns of a character as hexadecimal numbers, lowest bit at the top. First the
    // characters from the space to Z, in their order.
    private static readonly byte[] Ascii = Convert.FromHexString(
        "0000000000" + "00005F0000" + "0007000700" + "147F147F14" + "242A7F2A12" + "2313086462" +
        "3649562050" + "0000070000" + "001C224100" + "0041221C00" + "2A1C7F1C2A" + "08083E0808" +
        "0050300000" + "0808080808" + "0060600000" + "2010080402" + "3E5149453E" + "00427F4000" +
        "4261514946" + "2141454B31" + "1814127F10" + "2745454539" + "3C4A494930" + "0171090503" +
        "3649494936" + "064949291E" + "0036360000" + "0056360000" + "0814224100" + "1414141414" +
        "0041221408" + "0201510906" + "3E415D551E" + "7E1111117E" + "7F49494936" + "3E41414122" +
        "7F4141221C" + "7F49494941" + "7F09090901" + "3E4149497A" + "7F0808087F" + "00417F4100" +
        "2040413F01" + "7F08142241" + "7F40404040" + "7F020C027F" + "7F0408107F" + "3E4141413E" +
        "7F09090906" + "3E4151215E" + "7F09192946" + "4649494931" + "01017F0101" + "3F4040403F" +
        "1F2040201F" + "3F4038403F" + "6314081463" + "0708700807" + "6151494543");

    private static readonly Dictionary<int, byte[]> More = new Dictionary<char, string>
    {
        ['А'] = "7E1111117E", ['Б'] = "7F49494931", ['В'] = "7F49494936", ['Г'] = "7F01010101",
        ['Ґ'] = "7E02020203", ['Д'] = "603E213F60", ['Е'] = "7F49494941", ['Є'] = "3E49494122",
        ['Ж'] = "77087F0877", ['З'] = "2241494936", ['И'] = "7F1008047F", ['І'] = "00417F4100",
        ['Ї'] = "00457C4500", ['Й'] = "7C2111097C", ['К'] = "7F08142241", ['Л'] = "403E01017F",
        ['М'] = "7F020C027F", ['Н'] = "7F0808087F", ['О'] = "3E4141413E", ['П'] = "7F0101017F",
        ['Р'] = "7F09090906", ['С'] = "3E41414122", ['Т'] = "01017F0101", ['У'] = "274848483F",
        ['Ф'] = "0E117F110E", ['Х'] = "6314081463", ['Ц'] = "3F20203F60", ['Ч'] = "070808087F",
        ['Ш'] = "7F407F407F", ['Щ'] = "3F203F207F", ['Ь'] = "7F48484830", ['Ю'] = "7F083E413E",
        ['Я'] = "462919097F", ['♥'] = "0E1F3E1F0E"
    }.ToDictionary(g => (int)g.Key, g => Convert.FromHexString(g.Value));

    private static int Capital(int c) => c switch
    {
        >= 'a' and <= 'z' => c - 'a' + 'A',
        >= 0x0430 and <= 0x044F => c - 0x20,
        0x0454 or 0x0456 or 0x0457 => c - 0x50,
        0x0491 => 0x0490,
        0x2019 or 0x02BC or 0x2018 => '\'',
        0x2013 or 0x2014 => '-',
        _ => c,
    };

    private static ReadOnlySpan<byte> Glyph(int character)
    {
        int c = Capital(character);
        if (More.TryGetValue(c, out byte[]? glyph)) return glyph;
        return Ascii.AsSpan((c is >= ' ' and <= 'Z' ? c - ' ' : '?' - ' ') * Columns, Columns);
    }

    /// <summary>The columns of a whole text, six for each character.</summary>
    public static byte[] ColumnsOf(string text)
    {
        var columns = new List<byte>();
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (columns.Count + Advance > MaxColumns) break;
            columns.AddRange(Glyph(rune.Value));
            columns.Add(0);
        }
        return [.. columns];
    }
}
