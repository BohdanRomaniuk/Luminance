namespace Luminance.Core.Imaging;

/// <summary>
/// The string as a witness: LEDs with neighbouring numbers are at most one piece of wire apart. A
/// number whose neighbours are somewhere else was read wrongly, or it was seen in a mirror.
/// </summary>
internal static class StringCheck
{
    private const int Span = 4;           // neighbours looked at on each side
    private const float Slack = 1.4f;     // allowance on the length of the wire

    /// <summary>Removes the LEDs that contradict most of their neighbours.</summary>
    public static void Apply(Dictionary<int, Spot> leds)
    {
        if (leds.Count < 8) return;
        int[] numbers = [.. leds.Keys.Order()];
        Spot[] at = [.. numbers.Select(n => leds[n])];

        // How long one piece of wire is in this picture follows from the LEDs that were read.
        var steps = new List<float>();
        for (int i = 1; i < numbers.Length; ++i)
        {
            if (numbers[i] - numbers[i - 1] == 1) steps.Add(Distance(at[i], at[i - 1]));
        }
        if (steps.Count < 5) return;
        steps.Sort();
        float wire = MathF.Min(steps[(int)(0.9f * (steps.Count - 1))], 2.5f * steps[steps.Count / 2]) * Slack;

        var alive = new bool[numbers.Length];
        Array.Fill(alive, true);
        for (int round = 0; round < 3; ++round)
        {
            // The worst go first: next to a wrong one, right ones look suspicious as well.
            float most = round == 0 ? 0.75f : 0.5f;
            var next = (bool[])alive.Clone();
            for (int i = 0; i < numbers.Length; ++i)
            {
                if (!alive[i]) continue;
                int near = 0, far = 0;
                foreach (int j in Neighbours(numbers, i))
                {
                    if (!alive[j]) continue;
                    ++near;
                    if (Distance(at[i], at[j]) > wire * Math.Abs(numbers[i] - numbers[j])) ++far;
                }
                if (near > 0 && far > most * near) next[i] = false;
            }
            bool changed = !next.AsSpan().SequenceEqual(alive);
            alive = next;
            if (!changed && round > 0) break;
        }
        for (int i = 0; i < numbers.Length; ++i)
        {
            if (!alive[i]) leds.Remove(numbers[i]);
        }
    }

    private static IEnumerable<int> Neighbours(int[] numbers, int i)
    {
        for (int j = i - 1; j >= 0 && numbers[i] - numbers[j] <= Span; --j) yield return j;
        for (int j = i + 1; j < numbers.Length && numbers[j] - numbers[i] <= Span; ++j) yield return j;
    }

    private static float Distance(Spot a, Spot b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
