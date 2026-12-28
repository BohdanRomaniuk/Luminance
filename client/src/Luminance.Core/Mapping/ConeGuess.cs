using System.Numerics;
using Luminance.Core.Imaging;

namespace Luminance.Core.Mapping;

/// <summary>
/// A first idea of the tree from one photograph: a cone as high and as wide as the lights in the
/// picture. Every LED is put where its line of sight meets the cone.
/// </summary>
internal sealed class ConeGuess
{
    private readonly Dictionary<int, Vector3> _leds = [];
    private readonly double _roll;

    /// <summary>LEDs hang a little inside the outline of the tree.</summary>
    public const double TypicalDepth = 0.88;

    /// <summary>In heights of the tree, from the trunk to the camera.</summary>
    public double Distance { get; private set; }

    /// <summary>Of the camera above the lowest LEDs.</summary>
    public double Eye { get; private set; }
    public double Pitch { get; }

    /// <summary>Of the tree at the lowest LEDs.</summary>
    public double Radius { get; }

    /// <summary>Angle between the middle of the picture and the trunk, positive if the trunk is on the right.</summary>
    public double Sideways { get; }

    /// <summary>The places of the LEDs, with this camera in front of the tree.</summary>
    public IReadOnlyDictionary<int, Vector3> Leds => _leds;

    public ConeGuess(ViewReading view, Viewpoint point)
    {
        double f = point.Focal, cx = point.CentreX ?? view.Width / 2.0, cy = point.CentreY ?? view.Height / 2.0;
        Pitch = point.Pitch;
        _roll = point.Roll;
        (double sin, double cos) = Math.SinCos(_roll);
        // The picture as an upright phone would have taken it, in pixels from the middle of the lens.
        Dictionary<int, (double X, double Y)> at = view.Leds.ToDictionary(p => p.Key,
            p => (cos * (p.Value.X - cx) + sin * (p.Value.Y - cy), cos * (p.Value.Y - cy) - sin * (p.Value.X - cx)));
        // Slopes of the lines of sight: to the side of the trunk and upwards.
        Sideways = Math.Atan(Share([.. at.Values.Select(s => s.X).Order()], 0.5) / f);
        (double Side, double Rise)[] slopes = [.. at.Values.Select(s => (Math.Tan(Math.Atan(s.X / f) - Sideways), Math.Tan(Pitch - Math.Atan(s.Y / f))))];
        double[] rises = [.. slopes.Select(s => s.Rise).Order()];
        double up = Share(rises, 0.995), down = Share(rises, 0.005), thickness = 0.2;    // radius / distance

        // The tree is 1 high. Its highest LED hangs at the trunk, but the lowest ones in the picture hang in
        // front, on the edge that is closest to the camera, and the widest ones at the sides. So the
        // distance depends on the thickness and the thickness on the distance.
        for (int round = 0; round < 12; ++round)
        {
            double front = 1 - TypicalDepth * thickness;
            Distance = 1 / Math.Max(up - down * front, 0.05);
            Eye = -Distance * front * down;
            double[] outline =
            [
                .. slopes.Select(s => (Width: Math.Abs(s.Side), Height: Eye + s.Rise * Distance)).Where(s => s.Height is > 0 and < 0.6)
                    .Select(s => s.Width / (1 - s.Height)).Order(),
            ];
            if (outline.Length > 0) thickness = Math.Clamp(Share(outline, 0.95), 0.03, 0.6);
        }
        Radius = Math.Clamp(Distance * thickness, 0.08, 0.8);

        var cone = new Cone((float)(Radius * TypicalDepth), (float)(-Radius * TypicalDepth));
        foreach ((int led, (double x, double y)) in at)
        {
            // The line of sight, with the trunk straight ahead.
            double side = Math.Atan(x / f) - Sideways, rise = Pitch - Math.Atan(y / f);
            var ray = new Ray(new Vector3(0, (float)Eye, (float)Distance), new Vector3((float)Math.Sin(side), (float)Math.Tan(rise), (float)-Math.Cos(side)));
            _leds[led] = ray.At(cone.Meet(ray).In);
        }
    }

    /// <summary>The camera as the solver describes it, standing at the given angle round the tree.</summary>
    /// <param name="turn">In radians.</param>
    public (double[] Turn, double[] Shift) Camera(double turn)
    {
        // The camera looks at the trunk, turned by the angle at which it saw it, tilted and rolled.
        double look = turn + Math.PI - Sideways;
        (double sin, double cos) = Math.SinCos(look);
        (double sp, double cp) = Math.SinCos(Pitch);
        double[] forward = [sin * cp, sp, cos * cp], level = [-cos, 0, sin];
        double[] below =
        [
            forward[1] * level[2] - forward[2] * level[1], forward[2] * level[0] - forward[0] * level[2],
            forward[0] * level[1] - forward[1] * level[0],
        ];
        (double sr, double cr) = Math.SinCos(_roll);
        double[] r = [.. level.Zip(below, (a, b) => cr * a - sr * b), .. level.Zip(below, (a, b) => sr * a + cr * b), .. forward];
        double[] place = [Distance * Math.Sin(turn), Eye, Distance * Math.Cos(turn)];
        double[] shift = [.. Enumerable.Range(0, 3).Select(i => -(r[3 * i] * place[0] + r[3 * i + 1] * place[1] + r[3 * i + 2] * place[2]))];
        return (r, shift);
    }

    private static double Share(double[] sorted, double share) => sorted[(int)Math.Round(share * (sorted.Length - 1))];
}
