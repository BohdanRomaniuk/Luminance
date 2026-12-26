using System.Numerics;

namespace Luminance.Core.Mapping;

/// <summary>
/// Calculates the places of the LEDs, the places of the phone and the shape of the tree together, so
/// that all of them fit all photographs as well as possible (bundle adjustment, solved with the
/// method of Levenberg and Marquardt).
/// </summary>
/// <remarks>
/// <para>
/// An LED seen from two sides is measured. For one seen from a single side the photograph gives only a
/// ray; where on it the LED hangs follows from a weak pull towards the cone the string is wound
/// round. The same pull holds the trunk at x = z = 0 and keeps views together that share only a few LEDs.
/// </para>
/// <para>
/// The world has the height of the tree as its unit, y pointing up. A camera has x to the right, y down
/// and z forwards. The LEDs are eliminated from the equations, so that only a small system for the
/// cameras has to be solved in every step.
/// </para>
/// </remarks>
internal sealed class TreeSolver
{
    /// <summary>One LED in one photograph, in pixels from the middle of the lens.</summary>
    /// <param name="Spread">How uncertain the place is, in pixels.</param>
    public readonly record struct Sight(int View, int Led, double U, double V, double Spread);

    private const double ConeSpread = 0.06;       // LEDs hang about this far from the cone, in tree heights
    private const double PlaceSpread = 0.15;      // weak hold of the cameras at their first guess
    private const double Robust = 3.0;            // beyond so many spreads an observation loses its weight
    private const int PerCamera = 6, Shared = 3;  // turn and shift of a camera; focal length, radius and slope of the cone

    private readonly Sight[] _sights;             // sorted by LED
    private readonly int[] _first;                // where the sights of an LED begin
    private readonly double[][] _shiftGuess;
    private readonly double[][] _gravity;
    private readonly double[] _gravitySpread;
    private readonly double _focalGuess, _radiusGuess, _slopeGuess, _focalSpread;

    // What is being looked for.
    private State _now;

    private sealed class State
    {
        public required double[][] Turn;      // 3 x 3 for each camera, row by row
        public required double[][] Shift;
        public required double[] Led;         // x, y, z of each LED
        public double Focal, Radius, Slope;   // the cone: radius at height y is Radius + Slope * y

        public State Copy() => new()
        {
            Turn = [.. Turn.Select(m => (double[])m.Clone())],
            Shift = [.. Shift.Select(m => (double[])m.Clone())],
            Led = (double[])Led.Clone(),
            Focal = Focal,
            Radius = Radius,
            Slope = Slope,
        };
    }

    /// <param name="sights">All observations. LEDs without any are ignored.</param>
    /// <param name="cameras">First guess of the cameras: turn and shift of each.</param>
    /// <param name="places">First guess of the LEDs.</param>
    /// <param name="ups">What each phone felt as "up", see <see cref="Viewpoint.Up"/>.</param>
    public TreeSolver(IEnumerable<Sight> sights, IReadOnlyList<(double[] Turn, double[] Shift)> cameras, Vector3[] places,
        double focal, Cone cone, IReadOnlyList<Vector3?> ups, double focalSpread = 0.03)
    {
        _sights = [.. sights.OrderBy(s => s.Led)];
        _first = new int[places.Length + 1];
        foreach (Sight s in _sights) ++_first[s.Led + 1];
        for (int i = 0; i < places.Length; ++i) _first[i + 1] += _first[i];
        _now = new State
        {
            Turn = [.. cameras.Select(c => (double[])c.Turn.Clone())],
            Shift = [.. cameras.Select(c => (double[])c.Shift.Clone())],
            Led = [.. places.SelectMany(p => new double[] { p.X, p.Y, p.Z })],
            Focal = focal,
            Radius = cone.Radius,
            Slope = cone.Slope,
        };
        _shiftGuess = [.. cameras.Select(c => (double[])c.Shift.Clone())];
        _gravity = new double[cameras.Count][];
        _gravitySpread = new double[cameras.Count];
        for (int k = 0; k < cameras.Count; ++k)
        {
            Vector3 up = Vector3.Normalize(ups[k] ?? -Vector3.UnitY);
            _gravity[k] = [up.X, up.Y, up.Z];
            _gravitySpread[k] = ups[k] is null ? 0.15 : 0.03;
        }
        (_focalGuess, _radiusGuess, _slopeGuess, _focalSpread) = (focal, cone.Radius, cone.Slope, focalSpread);
    }

    private int Cameras => _now.Turn.Length;
    private int Leds => _first.Length - 1;

    /// <summary>The cone most LEDs hang on.</summary>
    public Cone Cone => new((float)_now.Radius, (float)_now.Slope);
    public Vector3 this[int led] => new((float)_now.Led[3 * led], (float)_now.Led[3 * led + 1], (float)_now.Led[3 * led + 2]);

    /// <summary>Where a camera stands.</summary>
    public Vector3 CameraPlace(int k)
    {
        double[] r = _now.Turn[k], t = _now.Shift[k];
        return new Vector3((float)-(r[0] * t[0] + r[3] * t[1] + r[6] * t[2]), (float)-(r[1] * t[0] + r[4] * t[1] + r[7] * t[2]),
            (float)-(r[2] * t[0] + r[5] * t[1] + r[8] * t[2]));
    }

    /// <summary>The line on which an observation says its LED hangs.</summary>
    public Ray RayOf(in Sight s)
    {
        double[] r = _now.Turn[s.View];
        double x = s.U / _now.Focal, y = s.V / _now.Focal;
        return new Ray(CameraPlace(s.View), new Vector3((float)(r[0] * x + r[3] * y + r[6]), (float)(r[1] * x + r[4] * y + r[7]),
            (float)(r[2] * x + r[5] * y + r[8])));
    }

    /// <summary>
    /// How much less exact than expected the observations turned out to be, at least 1. Branches move
    /// a little between two views, and lenses distort.
    /// </summary>
    public double Roughness { get; private set; } = 1;

    /// <summary>
    /// Distance between an observation and where the LED should have been seen, compared with what is
    /// usual for this tree: 1 is an ordinary error, 4 and more a wrong observation.
    /// </summary>
    public double Error(in Sight s) => Distance(s) / (s.Spread * Roughness);

    /// <summary>The same distance in pixels.</summary>
    public double Distance(in Sight s)
    {
        Project(_now, s, out double u, out double v, out _, out _, out _);
        return Math.Sqrt((u - s.U) * (u - s.U) + (v - s.V) * (v - s.V));
    }

    /// <summary>
    /// Improves everything until nothing changes any more. Starts tolerant, because the first guess may be
    /// far off, and becomes strict step by step.
    /// </summary>
    public void Solve()
    {
        foreach (double tolerance in new[] { 12.0, 5.0 }) Improve(tolerance * Robust, 25, false);
        foreach (double tolerance in new[] { 8.0, 3.0 }) Improve(tolerance * Robust, 25, true);
        for (int round = 0; round < 3; ++round)
        {
            double before = Roughness;
            Roughness = MeasureRoughness();
            Improve(Roughness * Robust, 60, true);
            if (round > 0 && Math.Abs(Roughness - before) < 0.1 * before) break;
        }
    }

    /// <summary>From the LEDs seen in two views or more; one seen once always fits.</summary>
    private double MeasureRoughness()
    {
        var errors = new List<double>();
        for (int i = 0; i < Leds; ++i)
        {
            if (_first[i + 1] - _first[i] < 2) continue;
            for (int m = _first[i]; m < _first[i + 1]; ++m) errors.Add(Distance(_sights[m]) / _sights[m].Spread);
        }
        if (errors.Count < 20) return 1;
        errors.Sort();
        return Math.Clamp(errors[errors.Count / 2] / 1.18, 1, 8);    // 1.18: middle of a bell curve in two directions
    }

    private static void Project(State s, in Sight sight, out double u, out double v, out double x, out double y, out double z)
    {
        double[] r = s.Turn[sight.View], t = s.Shift[sight.View], p = s.Led;
        int i = 3 * sight.Led;
        x = r[0] * p[i] + r[1] * p[i + 1] + r[2] * p[i + 2] + t[0];
        y = r[3] * p[i] + r[4] * p[i + 1] + r[5] * p[i + 2] + t[1];
        z = Math.Max(r[6] * p[i] + r[7] * p[i + 1] + r[8] * p[i + 2] + t[2], 0.05);
        u = s.Focal * x / z;
        v = s.Focal * y / z;
    }

    // Observations far off count less and less (Cauchy's function): one wrong LED must not bend the tree.
    private static double Weight(double e2, double limit) => 1 / (1 + e2 / (limit * limit));
    private static double Loss(double e2, double limit) => 0.5 * limit * limit * Math.Log(1 + e2 / (limit * limit));

    private double Cost(State s, double limit)
    {
        double sum = 0;
        for (int i = 0; i < Leds; ++i)
        {
            if (_first[i] == _first[i + 1]) continue;
            for (int m = _first[i]; m < _first[i + 1]; ++m)
            {
                Project(s, _sights[m], out double u, out double v, out _, out _, out _);
                double du = (u - _sights[m].U) / _sights[m].Spread, dv = (v - _sights[m].V) / _sights[m].Spread;
                sum += Loss(du * du + dv * dv, limit);
            }
            double c = ConeError(s, i, out _);
            sum += Loss(c * c, limit);
        }
        for (int k = 0; k < Cameras; ++k)
        {
            for (int a = 0; a < 3; ++a)
            {
                double shift = (s.Shift[k][a] - _shiftGuess[k][a]) / PlaceSpread;
                double up = (s.Turn[k][3 * a + 1] - _gravity[k][a]) / _gravitySpread[k];
                sum += 0.5 * (shift * shift + up * up);
            }
        }
        double f = Math.Log(s.Focal / _focalGuess) / _focalSpread, r = (s.Radius - _radiusGuess) / 0.1, d = (s.Slope - _slopeGuess) / 0.15;
        return sum + 0.5 * (f * f + r * r + d * d);
    }

    // How far an LED hangs outside (+) or inside (-) the cone, in spreads.
    private static double ConeError(State s, int led, out double radius)
    {
        double x = s.Led[3 * led], y = s.Led[3 * led + 1], z = s.Led[3 * led + 2];
        radius = Math.Sqrt(x * x + z * z);
        return (radius - (s.Radius + s.Slope * y)) / ConeSpread;
    }

    private void Improve(double limit, int rounds, bool moveLeds)
    {
        int n = PerCamera * Cameras + Shared, f = PerCamera * Cameras;
        double damping = 1e-3, cost = Cost(_now, limit);
        var h = new double[n, n];
        var g = new double[n];
        var v = new double[Leds][];       // 3 x 3 for each LED, 9 numbers
        var w = new double[Leds][,];      // 3 x n
        var gp = new double[Leds][];

        for (int round = 0; round < rounds; ++round)
        {
            Linearise(limit, moveLeds, h, g, v, w, gp);
            bool better = false;
            double before = cost;
            for (int attempt = 0; attempt < 8 && !better; ++attempt)
            {
                State? next = Step(damping, moveLeds, h, g, v, w, gp);
                double nextCost = next is null ? double.MaxValue : Cost(next, limit);
                if (nextCost < cost)
                {
                    _now = next!;
                    cost = nextCost;
                    damping = Math.Max(damping / 5, 1e-9);
                    better = true;
                }
                else
                {
                    damping *= 4;
                }
            }
            if (!better || before - cost < 1e-7 * before) break;
        }

        void Linearise(double limit, bool moveLeds, double[,] h, double[] g, double[][] v, double[][,] w, double[][] gp)
        {
            Array.Clear(h);
            Array.Clear(g);
            Span<double> ju = stackalloc double[PerCamera + 1], jv = stackalloc double[PerCamera + 1], pu = stackalloc double[3], pv = stackalloc double[3];
            for (int i = 0; i < Leds; ++i)
            {
                if (_first[i] == _first[i + 1]) continue;
                double[] vi = v[i] = new double[9], gi = gp[i] = new double[3];
                double[,] wi = w[i] = new double[3, n];
                for (int m = _first[i]; m < _first[i + 1]; ++m)
                {
                    Sight s = _sights[m];
                    Project(_now, s, out double u, out double vv, out double x, out double y, out double z);
                    double inverse = 1 / s.Spread, eu = (u - s.U) * inverse, ev = (vv - s.V) * inverse;
                    double weight = Weight(eu * eu + ev * ev, limit), a = _now.Focal / z * inverse;
                    double[] r = _now.Turn[s.View], t = _now.Shift[s.View];
                    // How the two errors change when the point moves in the camera's own directions ...
                    double ux = a, uz = -a * x / z, vy = a, vz = -a * y / z;
                    double rx = x - t[0], ry = y - t[1], rz = z - t[2];
                    // ... when the camera turns (about its own axes) and shifts ...
                    ju[0] = uz * ry;
                    ju[1] = ux * rz - uz * rx;
                    ju[2] = -ux * ry;
                    ju[3] = ux;
                    ju[4] = 0;
                    ju[5] = uz;
                    jv[0] = -vy * rz + vz * ry;
                    jv[1] = -vz * rx;
                    jv[2] = vy * rx;
                    jv[3] = 0;
                    jv[4] = vy;
                    jv[5] = vz;
                    // ... when the focal length grows ...
                    ju[6] = u * inverse;
                    jv[6] = vv * inverse;
                    // ... and when the LED moves in the world.
                    for (int c = 0; c < 3; ++c)
                    {
                        pu[c] = ux * r[c] + uz * r[6 + c];
                        pv[c] = vy * r[3 + c] + vz * r[6 + c];
                    }

                    int k = PerCamera * s.View;
                    for (int c = 0; c <= PerCamera; ++c)
                    {
                        int row = c < PerCamera ? k + c : f;
                        double wu = weight * ju[c], wv = weight * jv[c];
                        g[row] += wu * eu + wv * ev;
                        for (int d = 0; d <= PerCamera; ++d) h[row, d < PerCamera ? k + d : f] += wu * ju[d] + wv * jv[d];
                        for (int d = 0; d < 3; ++d) wi[d, row] += wu * pu[d] + wv * pv[d];
                    }
                    for (int c = 0; c < 3; ++c)
                    {
                        gi[c] += weight * (pu[c] * eu + pv[c] * ev);
                        for (int d = 0; d < 3; ++d) vi[3 * c + d] += weight * (pu[c] * pu[d] + pv[c] * pv[d]);
                    }
                }

                double e = ConeError(_now, i, out double radius), cw = Weight(e * e, limit) / (ConeSpread * ConeSpread);
                if (radius < 1e-4) continue;
                double nx = _now.Led[3 * i] / radius, ny = -_now.Slope, nz = _now.Led[3 * i + 2] / radius, height = _now.Led[3 * i + 1];
                ReadOnlySpan<double> jp = [nx, ny, nz], jc = [-1, -height];
                e *= ConeSpread;
                for (int c = 0; c < 3; ++c)
                {
                    gi[c] += cw * jp[c] * e;
                    for (int d = 0; d < 3; ++d) vi[3 * c + d] += cw * jp[c] * jp[d];
                    for (int d = 0; d < 2; ++d) wi[c, f + 1 + d] += cw * jp[c] * jc[d];
                }
                for (int c = 0; c < 2; ++c)
                {
                    g[f + 1 + c] += cw * jc[c] * e;
                    for (int d = 0; d < 2; ++d) h[f + 1 + c, f + 1 + d] += cw * jc[c] * jc[d];
                }
            }

            for (int k = 0; k < Cameras; ++k)
            {
                const double hold = 1 / (PlaceSpread * PlaceSpread);
                double level = 1 / (_gravitySpread[k] * _gravitySpread[k]);
                double[] r = _now.Turn[k];
                (double gx, double gy, double gz) = (r[1], r[4], r[7]);
                // Turning the camera by w moves "up" by the cross product of w and up.
                double[,] j = { { 0, gz, -gy }, { -gz, 0, gx }, { gy, -gx, 0 } };
                double[] off = [gx - _gravity[k][0], gy - _gravity[k][1], gz - _gravity[k][2]];
                int at = PerCamera * k;
                for (int a = 0; a < 3; ++a)
                {
                    h[at + 3 + a, at + 3 + a] += hold;
                    g[at + 3 + a] += hold * (_now.Shift[k][a] - _shiftGuess[k][a]);
                    for (int c = 0; c < 3; ++c)
                    {
                        g[at + c] += level * j[a, c] * off[a];
                        for (int d = 0; d < 3; ++d) h[at + c, at + d] += level * j[a, c] * j[a, d];
                    }
                }
            }
            h[f, f] += 1 / (_focalSpread * _focalSpread);
            g[f] += Math.Log(_now.Focal / _focalGuess) / (_focalSpread * _focalSpread);
            h[f + 1, f + 1] += 100;
            g[f + 1] += 100 * (_now.Radius - _radiusGuess);
            h[f + 2, f + 2] += 1 / 0.0225;
            g[f + 2] += (_now.Slope - _slopeGuess) / 0.0225;
        }
    }

    // One step downhill; null if the equations cannot be solved.
    private State? Step(double damping, bool moveLeds, double[,] h, double[] g, double[][] v, double[][,] w, double[][] gp)
    {
        int n = g.Length, f = n - Shared;
        var s = (double[,])h.Clone();
        var b = new double[n];
        for (int i = 0; i < n; ++i)
        {
            s[i, i] += damping * Math.Max(h[i, i], 1e-6) + 1e-12;
            b[i] = -g[i];
        }

        var inverse = new double[Leds][];
        if (moveLeds)
        {
            var wv = new double[3, n];
            var used = new List<int>();
            for (int i = 0; i < Leds; ++i)
            {
                if (_first[i] == _first[i + 1]) continue;
                double[] vi = (double[])v[i].Clone();
                double trace = vi[0] + vi[4] + vi[8];
                for (int c = 0; c < 3; ++c) vi[4 * c] += damping * trace + 1e-9;
                double[] u = inverse[i] = Invert(vi);

                used.Clear();
                for (int m = _first[i]; m < _first[i + 1]; ++m)
                {
                    for (int c = 0; c < PerCamera; ++c) used.Add(PerCamera * _sights[m].View + c);
                }
                for (int c = 0; c < Shared; ++c) used.Add(f + c);
                double[,] wi = w[i];
                foreach (int c in used)
                {
                    for (int a = 0; a < 3; ++a) wv[a, c] = u[3 * a] * wi[0, c] + u[3 * a + 1] * wi[1, c] + u[3 * a + 2] * wi[2, c];
                }
                foreach (int c in used)
                {
                    b[c] += wv[0, c] * gp[i][0] + wv[1, c] * gp[i][1] + wv[2, c] * gp[i][2];
                    foreach (int d in used) s[c, d] -= wv[0, c] * wi[0, d] + wv[1, c] * wi[1, d] + wv[2, c] * wi[2, d];
                }
            }
        }
        if (!SolvePositive(s, b)) return null;

        State next = _now.Copy();
        for (int k = 0; k < Cameras; ++k)
        {
            int at = PerCamera * k;
            next.Turn[k] = Turned(_now.Turn[k], b[at], b[at + 1], b[at + 2]);
            for (int a = 0; a < 3; ++a) next.Shift[k][a] += b[at + 3 + a];
        }
        next.Focal *= Math.Exp(Math.Clamp(b[f], -0.2, 0.2));
        next.Radius += b[f + 1];
        next.Slope += b[f + 2];
        if (moveLeds)
        {
            for (int i = 0; i < Leds; ++i)
            {
                if (_first[i] == _first[i + 1]) continue;
                Span<double> right = [gp[i][0], gp[i][1], gp[i][2]];
                double[,] wi = w[i];
                for (int a = 0; a < 3; ++a)
                {
                    for (int m = _first[i]; m < _first[i + 1]; ++m)
                    {
                        int at = PerCamera * _sights[m].View;
                        for (int c = 0; c < PerCamera; ++c) right[a] += wi[a, at + c] * b[at + c];
                    }
                    for (int c = 0; c < Shared; ++c) right[a] += wi[a, f + c] * b[f + c];
                }
                double[] u = inverse[i];
                for (int a = 0; a < 3; ++a) next.Led[3 * i + a] -= u[3 * a] * right[0] + u[3 * a + 1] * right[1] + u[3 * a + 2] * right[2];
            }
        }
        return next;
    }

    /// <summary>A camera turned further by a small angle about its own axes.</summary>
    private static double[] Turned(double[] r, double x, double y, double z)
    {
        double angle = Math.Sqrt(x * x + y * y + z * z);
        double a = angle < 1e-9 ? 1 : Math.Sin(angle) / angle, b = angle < 1e-9 ? 0.5 : (1 - Math.Cos(angle)) / (angle * angle);
        double[] m =
        [
            1 - b * (y * y + z * z), b * x * y - a * z, b * x * z + a * y,
            b * x * y + a * z, 1 - b * (x * x + z * z), b * y * z - a * x,
            b * x * z - a * y, b * y * z + a * x, 1 - b * (x * x + y * y),
        ];
        var result = new double[9];
        for (int i = 0; i < 3; ++i)
        {
            for (int j = 0; j < 3; ++j) result[3 * i + j] = m[3 * i] * r[j] + m[3 * i + 1] * r[3 + j] + m[3 * i + 2] * r[6 + j];
        }
        return result;
    }

    private static double[] Invert(double[] m)
    {
        double a = m[4] * m[8] - m[5] * m[7], b = m[5] * m[6] - m[3] * m[8], c = m[3] * m[7] - m[4] * m[6];
        double d = 1 / (m[0] * a + m[1] * b + m[2] * c);
        return
        [
            d * a, d * (m[2] * m[7] - m[1] * m[8]), d * (m[1] * m[5] - m[2] * m[4]),
            d * b, d * (m[0] * m[8] - m[2] * m[6]), d * (m[2] * m[3] - m[0] * m[5]),
            d * c, d * (m[1] * m[6] - m[0] * m[7]), d * (m[0] * m[4] - m[1] * m[3]),
        ];
    }

    // Cholesky: the matrix is symmetric and positive. The answer replaces b.
    private static bool SolvePositive(double[,] m, double[] b)
    {
        int n = b.Length;
        for (int j = 0; j < n; ++j)
        {
            double d = m[j, j];
            for (int k = 0; k < j; ++k) d -= m[j, k] * m[j, k];
            if (!(d > 0)) return false;
            d = Math.Sqrt(d);
            m[j, j] = d;
            for (int i = j + 1; i < n; ++i)
            {
                double sum = m[i, j];
                for (int k = 0; k < j; ++k) sum -= m[i, k] * m[j, k];
                m[i, j] = sum / d;
            }
        }
        for (int i = 0; i < n; ++i)
        {
            double sum = b[i];
            for (int k = 0; k < i; ++k) sum -= m[i, k] * b[k];
            b[i] = sum / m[i, i];
        }
        for (int i = n - 1; i >= 0; --i)
        {
            double sum = b[i];
            for (int k = i + 1; k < n; ++k) sum -= m[k, i] * b[k];
            b[i] = sum / m[i, i];
        }
        return true;
    }
}
