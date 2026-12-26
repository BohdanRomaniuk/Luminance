namespace Luminance.Core.Code;

/// <summary>
/// The colour code that gives every LED its number in a photograph: words of twelve colours from
/// the extended ternary Golay code. Any two words differ in at least six places, so one wrong
/// and one missing colour, or three missing ones, still leave no doubt about the number.
/// </summary>
/// <remarks>
/// A word is packed into two bits per picture, the first picture lowest; 0, 1 and 2 are red, green
/// and blue. This class defines the order of the words (docs/protocol.md refers to it).
/// </remarks>
public static class GolayCode
{
    /// <summary>Colours of a word, one for each code picture.</summary>
    public const int Length = 12;

    /// <summary>LEDs that can be told apart in one series.</summary>
    public const int Words = 729;

    /// <summary>A number is accepted if twice the wrong plus the missing colours are not more.</summary>
    public const int Limit = 3;

    // Neighbours on the string get words far apart in the natural order; found by a search for the
    // step that keeps similar words away from each other.
    private const int Step = 157;

    // The right half of the generator matrix [I | A]; the left one is the number in base 3.
    private static readonly byte[][] A =
    [
        [0, 1, 1, 1, 1, 1], [1, 0, 1, 2, 2, 1], [1, 1, 0, 1, 2, 2], [1, 2, 1, 0, 1, 2], [1, 2, 2, 1, 0, 1], [1, 1, 2, 2, 1, 0],
    ];

    // Each picture uses the colours in an order of its own. A string with an exchanged colour
    // order then gives no valid words, instead of valid words for the wrong numbers.
    private static readonly byte[] Sign = [1, 2, 1, 1, 2, 1, 2, 2, 1, 2, 1, 1], Offset = [1, 0, 2, 2, 1, 1, 0, 1, 2, 2, 2, 0];

    /// <summary>
    /// The words of the LEDs 0 to <paramref name="leds"/> - 1. First come the 606 words in which every
    /// colour appears at least twice; the reading of a spot relies on that.
    /// </summary>
    public static uint[] Table(int leds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(leds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(leds, Words);
        var all = Enumerable.Range(0, Words).Select(Word).ToArray();
        return [.. all.Where(EveryColourTwice).Concat(all.Where(w => !EveryColourTwice(w))).Take(leds)];
    }

    /// <summary>Colour of a word in code picture 0 to 11: 0 red, 1 green, 2 blue.</summary>
    public static int Symbol(uint word, int picture) => (int)(word >> (2 * picture)) & 3;

    /// <summary>
    /// The LED whose word fits the colours read from a spot, or -1 if that is not beyond doubt.
    /// </summary>
    /// <param name="symbols">Twelve colours; -1 for one that could not be read.</param>
    public static int Decode(ReadOnlySpan<sbyte> symbols, ReadOnlySpan<uint> table)
    {
        // Two bits per picture: compared at once, a difference leaves at least one of them set.
        uint seen = 0, mask = 0;
        int missing = 0;
        for (int i = 0; i < Length; ++i)
        {
            if (symbols[i] < 0) ++missing;
            else
            {
                seen |= (uint)symbols[i] << (2 * i);
                mask |= 1u << (2 * i);
            }
        }

        int best = -1, fewest = int.MaxValue;
        for (int led = 0; led < table.Length; ++led)
        {
            uint difference = seen ^ table[led];
            int wrong = System.Numerics.BitOperations.PopCount((difference | (difference >> 1)) & mask);
            if (wrong < fewest)
            {
                fewest = wrong;
                best = led;
            }
        }
        return best >= 0 && 2 * fewest + missing <= Limit ? best : -1;
    }

    private static uint Word(int number)
    {
        int rest = number * Step % Words;
        Span<int> word = stackalloc int[Length];
        for (int i = 0; i < 6; ++i)
        {
            word[i] = rest % 3;
            rest /= 3;
        }
        for (int j = 0; j < 6; ++j)
        {
            int sum = 0;
            for (int i = 0; i < 6; ++i) sum += word[i] * A[i][j];
            word[6 + j] = sum % 3;
        }

        uint packed = 0;
        for (int i = 0; i < Length; ++i) packed |= (uint)((Sign[i] * word[i] + Offset[i]) % 3) << (2 * i);
        return packed;
    }

    private static bool EveryColourTwice(uint word)
    {
        Span<int> count = stackalloc int[3];
        for (int i = 0; i < Length; ++i) ++count[Symbol(word, i)];
        return count[0] >= 2 && count[1] >= 2 && count[2] >= 2;
    }
}
