using System.Numerics;
using Luminance.Core.Imaging;

namespace Luminance.Core.Mapping;

/// <summary>One view of the tree, read, and where it was taken from.</summary>
public sealed record ScannedView(ViewReading Reading, Viewpoint Viewpoint);

/// <summary>Where the phone stood for a view, as found out by the calculation.</summary>
/// <param name="Turn">In turns round the tree, 0 in front, 0.25 on the right.</param>
/// <param name="Distance">From the trunk, in heights of the tree.</param>
public readonly record struct ViewPlace(float Turn, float Distance);

/// <summary>A map together with what its maker knows about it.</summary>
/// <param name="Seen">LEDs that at least one view has shown.</param>
/// <param name="Measured">LEDs seen from two or more sides, whose depth is measured as well.</param>
/// <param name="Places">Of each view; null for a view that does not fit the others and was left out.</param>
/// <param name="Error">Typical distance between where an LED was seen and where the map says, in pixels.</param>
public sealed record MapResult(LedMap Map, int Seen, int Measured, IReadOnlyList<ViewPlace?> Places, float Error)
{
    /// <summary>Share of the LEDs that were seen, 0 to 1.</summary>
    public double Coverage => Seen / (double)Map.Count;
}

/// <summary>Makes the map of the tree from one or several views.</summary>
public static class MapBuilder
{
    private const int LeastLeds = 6;          // a view with fewer is of no use
    private const double Doubtful = 4;        // spreads beyond which an observation is not believed
    private const int EnoughShared = 5;       // LEDs two views must have in common to be joined

    /// <summary>A view with its place in the list and the first guess made from it.</summary>
    private sealed record Usable(int Index, ScannedView View, ConeGuess Guess)
    {
        public double Turn { get; set; }
    }

    /// <param name="views">The first one is the front of the tree.</param>
    /// <param name="id">Identity of the new map.</param>
    /// <exception cref="InvalidOperationException">No view shows enough LEDs.</exception>
    public static MapResult Build(int leds, IReadOnlyList<ScannedView> views, uint id)
    {
        List<Usable> usable =
        [
            .. views.Select((view, index) => (view, index)).Where(v => v.view.Reading.Leds.Count >= LeastLeds)
                .Select(v => new Usable(v.index, v.view, new ConeGuess(v.view.Reading, v.view.Viewpoint))),
        ];
        if (usable.Count == 0) throw new InvalidOperationException("No view shows enough LEDs.");
        Join(usable);

        TreeSolver solver;
        TreeSolver.Sight[] sights;
        while (true)
        {
            sights = Sights(usable);
            solver = Solve(leds, usable, sights);
            // A view whose LEDs mostly disagree was joined wrongly, or somebody has moved the tree.
            var wrong = sights.GroupBy(s => s.View)
                .Select(own => (View: own.Key, Share: own.Count(s => solver.Error(s) > Doubtful) / (double)own.Count())).MaxBy(v => v.Share);
            if (usable.Count == 1 || wrong.Share <= 0.5) break;
            usable.RemoveAt(wrong.View);
        }

        // The first view is the front: turn everything until the phone stood in the direction of z. If that view was left
        // out, the phone itself knows roughly how far it was from there to the next one.
        Vector3 place = solver.CameraPlace(0);
        float way = usable[0].View.Viewpoint.Turn - views[0].Viewpoint.Turn ?? 0f;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Tau * way - MathF.Atan2(place.X, place.Z));

        var measured = new Vector3?[leds];
        var sides = new int[leds];
        IReadOnlyList<Ray>[] rays = [.. Enumerable.Repeat<IReadOnlyList<Ray>>([], leds)];
        var errors = new List<double>();
        foreach (var group in sights.GroupBy(s => s.Led))
        {
            rays[group.Key] = [.. group.Select(s => solver.RayOf(s)).Select(r => new Ray(Vector3.Transform(r.From, turn), Vector3.Transform(r.Way, turn)))];
            TreeSolver.Sight[] believed = [.. group.Where(s => solver.Error(s) <= Doubtful)];
            sides[group.Key] = believed.Length;
            if (believed.Length < 2) continue;
            measured[group.Key] = Vector3.Transform(solver[group.Key], turn);
            errors.AddRange(believed.Select(s => solver.Distance(s)));
        }
        errors.Sort();

        LedMap map = new LedString(measured, sides, rays, solver.Cone).ToMap(usable.Count > 1 ? MapView.AllSides : MapView.FrontOnly, id);
        var places = new ViewPlace?[views.Count];
        for (int k = 0; k < usable.Count; ++k)
        {
            Vector3 c = Vector3.Transform(solver.CameraPlace(k), turn);
            places[usable[k].Index] = new ViewPlace(MathF.Atan2(c.X, c.Z) / MathF.Tau, MathF.Sqrt(c.X * c.X + c.Z * c.Z));
        }
        return new MapResult(map, map.Leds.ToArray().Count(p => !p.Flags.HasFlag(LedFlags.Interpolated)),
            map.Leds.ToArray().Count(p => p.Flags == LedFlags.None), places, errors.Count > 0 ? (float)errors[errors.Count / 2] : 0f);
    }

    /// <summary>The LEDs of all views as the solver wants them.</summary>
    private static TreeSolver.Sight[] Sights(List<Usable> views)
    {
        var sights = new List<TreeSolver.Sight>();
        for (int k = 0; k < views.Count; ++k)
        {
            (ViewReading reading, Viewpoint point) = views[k].View;
            float cx = point.CentreX ?? reading.Width / 2f, cy = point.CentreY ?? reading.Height / 2f;
            float[] brightness = [.. reading.Leds.Values.Select(s => s.Brightness).Order()];
            float usual = brightness[(int)(0.75 * (brightness.Length - 1))];
            foreach ((int led, Spot s) in reading.Leds)
            {
                sights.Add(new TreeSolver.Sight(k, led, s.X - cx, s.Y - cy, SpreadOf(s, usual) * point.Focal / 1400));
            }
        }
        return [.. sights];
    }

    /// <summary>
    /// How far a spot may be from its LED, in pixels. A bright spot is the LED itself. Of a hidden
    /// one only the needles round it are seen, and they shine somewhere near it.
    /// </summary>
    private static double SpreadOf(Spot spot, float usual) => Math.Clamp(1.2 * Math.Sqrt(usual / Math.Max(spot.Brightness, 1e-6f)), 1.2, 12);

    /// <summary>
    /// Finds out how far round the tree the views were taken from each other: LEDs seen in two
    /// views must be at the same place of the cone.
    /// </summary>
    private static void Join(List<Usable> views)
    {
        List<Usable> joined = [views[0]], open = [.. views.Skip(1)];
        while (open.Count > 0)
        {
            // Next the view that shares the most LEDs with those already joined.
            (Usable view, List<double> votes) = open.Select(v => (v, Votes(v, joined))).MaxBy(v => v.Item2.Count);
            float? hint = view.View.Viewpoint.Turn - (views[0].View.Viewpoint.Turn ?? 0);
            view.Turn = votes.Count >= EnoughShared ? Middle(votes) : Math.Tau * (hint ?? view.Index / (double)(views[^1].Index + 1));
            joined.Add(view);
            open.Remove(view);
        }

        static List<double> Votes(Usable view, List<Usable> joined)
        {
            var votes = new List<double>();
            foreach (Usable other in joined)
            {
                foreach ((int led, Vector3 p) in view.Guess.Leds)
                {
                    if (!other.Guess.Leds.TryGetValue(led, out Vector3 q) || AtEdge(view.Guess, p) || AtEdge(other.Guess, q)) continue;
                    votes.Add(other.Turn + Math.Atan2(q.X, q.Z) - Math.Atan2(p.X, p.Z));
                }
            }
            return votes;
        }

        // Near the outline a small error in the picture is a large one on the way round.
        static bool AtEdge(ConeGuess guess, Vector3 p) => Math.Abs(Math.Atan2(p.X, p.Z)) > 1.2 || guess.Radius * (1 - p.Y) < 0.03;
    }

    /// <summary>The angle that is closest to all others.</summary>
    private static double Middle(List<double> angles) => angles.MinBy(a => angles.Sum(b => Math.Abs(Math.IEEERemainder(a - b, Math.Tau))));

    private static TreeSolver Solve(int leds, List<Usable> views, TreeSolver.Sight[] sights)
    {
        // Every LED starts at the mean of what the views say; one seen from straight ahead counts most.
        var places = new Vector3[leds];
        var weights = new float[leds];
        foreach (Usable view in views)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)view.Turn);
            foreach ((int led, Vector3 p) in view.Guess.Leds)
            {
                float ahead = MathF.Max(MathF.Cos(MathF.Atan2(p.X, p.Z)), 0.05f), weight = ahead * ahead;
                places[led] += weight * Vector3.Transform(p, turn);
                weights[led] += weight;
            }
        }
        for (int i = 0; i < leds; ++i)
        {
            if (weights[i] > 0) places[i] /= weights[i];
        }
        double[] radii = [.. views.Select(v => v.Guess.Radius).Order()];
        var radius = (float)(ConeGuess.TypicalDepth * radii[radii.Length / 2]);
        var solver = new TreeSolver(sights, [.. views.Select(v => v.Guess.Camera(v.Turn))], places, views.Average(v => v.View.Viewpoint.Focal),
            new Cone(radius, -radius), [.. views.Select(v => v.View.Viewpoint.Up)]);
        // One view alone does not say how thick the tree is; there the first guess stands.
        if (views.Count > 1) solver.Solve();
        return solver;
    }
}
