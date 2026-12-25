namespace Luminance.Core.Films;

/// <summary>Finds the few colours that stand for all the colours of some pictures (median cut).</summary>
internal static class ColorReducer
{
    /// <param name="pictures">0xRRGGBB for each point as an LED gets it, negative where it is empty.</param>
    /// <returns>Colours as 0xRRGGBB, and for each picture the numbers of its points: 0 where it is empty, 1 for the
    /// first colour.</returns>
    public static (int[] Colors, byte[][] Numbers) Reduce(IReadOnlyList<int[]> pictures, int most)
    {
        var counts = new Dictionary<int, int>();    // how often each colour occurs
        foreach (int color in pictures.SelectMany(p => p))
        {
            if (color >= 0) counts[color] = counts.GetValueOrDefault(color) + 1;
        }

        // All colours in one box; then the box with the greatest variety is cut in two, until there are enough.
        var boxes = new List<Box>();
        if (counts.Count > 0) boxes.Add(Box.Of([.. counts.Keys]));
        while (boxes.Count > 0 && boxes.Count < most)
        {
            Box widest = boxes.MaxBy(b => b.Width)!;
            if (widest.Width <= 0f) break;
            (int[] low, int[] high) = widest.Cut(counts);
            boxes.Remove(widest);
            boxes.Add(Box.Of(low));
            boxes.Add(Box.Of(high));
        }

        var colors = new int[boxes.Count];
        var numberOf = new Dictionary<int, byte>();
        for (int i = 0; i < boxes.Count; ++i)
        {
            colors[i] = boxes[i].Average(counts);
            foreach (int color in boxes[i].Colors) numberOf[color] = (byte)(i + 1);
        }
        return (colors, [.. pictures.Select(points => points.Select(p => p >= 0 ? numberOf[p] : (byte)0).ToArray())]);
    }

    private static int Channel(int color, int shift) => (color >> shift) & 255;

    /// <summary>Some of the colours.</summary>
    /// <param name="Shift">Where to find the channel (red 16, green 8, blue 0) in which they differ most.</param>
    /// <param name="Width">How much they differ in it, as the eye sees it.</param>
    private sealed record Box(int[] Colors, int Shift, float Width)
    {
        public static Box Of(int[] colors)
        {
            (int shift, float width) = ((int[])[8, 16, 0]).Select(s => (s, Eye(colors.Max(c => Channel(c, s))) - Eye(colors.Min(c => Channel(c, s))))).MaxBy(c => c.Item2);
            return new Box(colors, shift, width);

            static float Eye(int v) => Light.Eye(v / 255f);
        }

        /// <summary>Between two different values, as near as possible to where half of the points lie on each side.</summary>
        public (int[] Low, int[] High) Cut(Dictionary<int, int> counts)
        {
            int[] sorted = [.. Colors.OrderBy(c => Channel(c, Shift))];
            int all = sorted.Sum(c => counts[c]), passed = 0, cut = 0, least = int.MaxValue;
            for (int i = 1; i < sorted.Length; ++i)
            {
                passed += counts[sorted[i - 1]];
                int off = Math.Abs(2 * passed - all);
                if (Channel(sorted[i], Shift) != Channel(sorted[i - 1], Shift) && off < least) (least, cut) = (off, i);
            }
            return (sorted[..cut], sorted[cut..]);
        }

        public int Average(Dictionary<int, int> counts)
        {
            double all = Colors.Sum(c => counts[c]);
            return ((int[])[16, 8, 0]).Sum(shift => (int)Math.Round(Colors.Sum(c => (double)Channel(c, shift) * counts[c]) / all) << shift);
        }
    }
}
