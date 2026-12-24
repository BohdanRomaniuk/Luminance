namespace Luminance.Core.Code;

/// <summary>What an LED shows in a picture of the scan. The numbers are those of the protocol.</summary>
public enum ScanColor : byte
{
    Dark,
    Red,
    Green,
    Blue,
}

/// <summary>
/// The 16 pictures one view of the tree consists of: dark, all red, all green, all blue, and twelve
/// code pictures.
/// </summary>
public sealed class ScanSeries
{
    public const int Pictures = 16;

    /// <summary>The first of the code pictures.</summary>
    public const int FirstCode = 4;

    private readonly uint[] _table;

    public ScanSeries(int leds) => _table = GolayCode.Table(leds);

    public int Leds => _table.Length;

    /// <summary>The words of all LEDs, for <see cref="GolayCode.Decode"/>.</summary>
    public ReadOnlySpan<uint> Table => _table;

    public ScanColor ColorOf(int led, int picture) => picture switch
    {
        0 => ScanColor.Dark,
        < FirstCode => (ScanColor)picture,
        _ => (ScanColor)(GolayCode.Symbol(_table[led], picture - FirstCode) + 1),
    };

    /// <summary>A picture as the controller wants it: two bits for each LED.</summary>
    public byte[] Bits(int picture)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(picture);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(picture, Pictures);
        var bits = new byte[(Leds + 3) / 4];
        for (int led = 0; led < Leds; ++led) bits[led >> 2] |= (byte)((int)ColorOf(led, picture) << ((led & 3) * 2));
        return bits;
    }
}
