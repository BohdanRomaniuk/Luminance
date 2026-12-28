namespace Luminance.Core.Code;

/// <summary>
/// Turns the colours a camera measured at a spot of light into the symbols of the code. The camera
/// does not see a pure red, green and blue, and every phone mixes them differently. How this one
/// sees them is learnt from the pictures themselves.
/// </summary>
/// <remarks>
/// A spot is given as 15 colours (<see cref="Values"/> numbers: red, green, blue of the pictures 1 to
/// 15), linear and without the light of the room.
/// </remarks>
public static class SpotColors
{
    /// <summary>Numbers per spot.</summary>
    public const int Values = 3 * (ScanSeries.Pictures - 1);

    /// <summary>Spots, the brightest ones, from which <see cref="Common"/> learns the three colours.</summary>
    public const int SpotsToLearnFrom = 60;

    private const int Rounds = 6;
    private const double Clear = 0.3;    // share by which one colour must lead to be believed
    private const double Own = 3.0;      // weight of the common colours against those of the spot itself

    /// <summary>A colour as shares of red, green and blue.</summary>
    public readonly record struct Shares(double R, double G, double B)
    {
        internal static Shares Of(double r, double g, double b)
        {
            r = Math.Max(r, 0);
            g = Math.Max(g, 0);
            b = Math.Max(b, 0);
            double sum = r + g + b;
            return sum > 0 ? new Shares(r / sum, g / sum, b / sum) : default;
        }

        internal double Distance2(in Shares o) => (R - o.R) * (R - o.R) + (G - o.G) * (G - o.G) + (B - o.B) * (B - o.B);

        public static Shares operator +(Shares a, Shares b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
        public static Shares operator *(double k, Shares a) => new(k * a.R, k * a.G, k * a.B);
    }

    /// <summary>
    /// The three colours of the LEDs as this phone sees them. The all red, all green and all blue
    /// pictures give the names and the starting values; an exchanged colour order of the string
    /// therefore corrects itself. The code pictures give the values: in the three others the light left over
    /// from the picture before is always of the same colour and would shift them.
    /// </summary>
    /// <param name="spots">The brightest spots, about <see cref="SpotsToLearnFrom"/>.</param>
    public static Shares[] Common(IReadOnlyList<float[]> spots)
    {
        var shares = spots.Select(ToShares).ToArray();
        var common = new Shares[3];
        for (int k = 0; k < 3; ++k) common[k] = Middle([.. shares.Select(s => s[k])]);

        for (int round = 0; round < Rounds; ++round)
        {
            var groups = new List<Shares>[] { [], [], [] };
            foreach (Shares[] spot in shares)
            {
                for (int i = 3; i < spot.Length; ++i)
                {
                    double r = spot[i].Distance2(common[0]), g = spot[i].Distance2(common[1]), b = spot[i].Distance2(common[2]);
                    groups[r <= g && r <= b ? 0 : g <= b ? 1 : 2].Add(spot[i]);
                }
            }
            for (int k = 0; k < 3; ++k)
            {
                if (groups[k].Count >= 3) common[k] = Middle(groups[k]);
            }
        }
        return common;
    }

    /// <summary>The twelve symbols of a spot: 0 red, 1 green, 2 blue, -1 not clear.</summary>
    public static void Read(ReadOnlySpan<float> spot, Shares[] common, Span<sbyte> symbols)
    {
        Shares[] seen = ToShares(spot);

        // Every LED and its surroundings colour the light a little; three steps from the common
        // colours towards those of this spot.
        var own = new Shares[3];
        for (int k = 0; k < 3; ++k) own[k] = 1 / (Own + 1) * (Own * common[k] + seen[k]);

        Span<Shares> parts = stackalloc Shares[GolayCode.Length];
        for (int round = 0; ; ++round)
        {
            for (int i = 0; i < parts.Length; ++i)
            {
                parts[i] = PartsOf(seen[3 + i], own);
                symbols[i] = Largest(parts[i]);
            }
            if (round == 2) break;
            for (int k = 0; k < 3; ++k)
            {
                Shares sum = Own * common[k] + seen[k];
                double weight = Own + 1;
                for (int i = 0; i < parts.Length; ++i)
                {
                    if (symbols[i] != k) continue;
                    sum += seen[3 + i];
                    ++weight;
                }
                own[k] = 1 / weight * sum;
            }
        }

        for (int i = 0; i < parts.Length; ++i)
        {
            (double r, double g, double b) = parts[i];
            double lead = symbols[i] switch
            {
                0 => r - Math.Max(g, b),
                1 => g - Math.Max(r, b),
                _ => b - Math.Max(r, g),
            };
            if (!(lead >= Clear)) symbols[i] = -1;
        }
    }

    private static sbyte Largest(in Shares p) => (sbyte)(p.R >= p.G && p.R >= p.B ? 0 : p.G >= p.B ? 1 : 2);

    private static Shares[] ToShares(float[] spot) => ToShares(spot.AsSpan());

    private static Shares[] ToShares(ReadOnlySpan<float> spot)
    {
        var shares = new Shares[spot.Length / 3];
        for (int i = 0; i < shares.Length; ++i) shares[i] = Shares.Of(spot[3 * i], spot[3 * i + 1], spot[3 * i + 2]);
        return shares;
    }

    /// <summary>The middle value of each channel, so that single strange spots have no influence.</summary>
    private static Shares Middle(IReadOnlyList<Shares> colors)
    {
        return Shares.Of(Median(c => c.R), Median(c => c.G), Median(c => c.B));

        double Median(Func<Shares, double> channel)
        {
            double[] values = [.. colors.Select(channel).Order()];
            return values.Length == 0 ? 0 : (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
        }
    }

    private static double Det(in Shares a, in Shares b, in Shares c) =>
        a.R * (b.G * c.B - b.B * c.G) - a.G * (b.R * c.B - b.B * c.R) + a.B * (b.R * c.G - b.G * c.R);

    /// <summary>How a colour is mixed from the three given ones; parts below zero do not count.</summary>
    private static Shares PartsOf(in Shares p, Shares[] c)
    {
        double whole = Det(c[0], c[1], c[2]);
        if (Math.Abs(whole) < 1e-6) return new Shares(1 / 3.0, 1 / 3.0, 1 / 3.0);
        return Shares.Of(Det(p, c[1], c[2]) / whole, Det(c[0], p, c[2]) / whole, Det(c[0], c[1], p) / whole);
    }
}
