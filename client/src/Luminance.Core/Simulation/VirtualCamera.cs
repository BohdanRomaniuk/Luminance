using System.Numerics;
using Luminance.Core.Imaging;

namespace Luminance.Core.Simulation;

/// <summary>Properties of the simulated phone and room.</summary>
public sealed record CameraSettings
{
    public int Width { get; init; } = 640;
    public int Height { get; init; } = 1152;

    /// <summary>Focal length in pixels; 1400 is a usual phone at 1080 x 1920, of which the picture is a part.</summary>
    public float Focal { get; init; } = 1400f;

    /// <summary>
    /// Light of an LED at full drive that hangs free and faces the camera, as a multiple of what
    /// makes the sensor burn out. At a drive of 20 of 255 this is about 4.
    /// </summary>
    public float Gain { get; init; } = 51f;

    /// <summary>Light of the room, as a share of what makes the sensor burn out.</summary>
    public float Room { get; init; } = 0.008f;

    /// <summary>Light particles that fill a pixel: fewer make more noise.</summary>
    public float FullWell { get; init; } = 3000f;

    /// <summary>How much the colours of the LEDs mix in the camera.</summary>
    public float Crosstalk { get; init; } = 0.2f;

    /// <summary>LEDs that are also seen in an ornament or a window, as a share of all.</summary>
    public float Reflections { get; init; } = 0.03f;

    /// <summary>Movement of the phone between two pictures in pixels.</summary>
    public float Shake { get; init; }

    /// <summary>Share of the picture before that is still in a frame.</summary>
    public float Bleed { get; init; }

    /// <summary>
    /// How much the lens bends straight lines: 0.05 moves a point at the corner of the picture outwards by 1 %.
    /// </summary>
    public float Distortion { get; init; }

    /// <summary>How far the branches have moved since the tree was measured, in metres.</summary>
    public float Sway { get; init; }
}

/// <summary>
/// A phone in front of a <see cref="VirtualTree"/>. It delivers what a real one would: LEDs behind
/// branches, burnt out spots, light scattered by the needles, reflections, noise, a colour of
/// its own and the coarse colour resolution of a video.
/// </summary>
public sealed class VirtualCamera
{
    private const float Peak = 1.6f;       // width of a spot in pixels at the usual focal length
    private const float ReadNoise = 5f;

    private readonly CameraSettings _settings;
    private readonly Chance _random;
    private readonly int _width, _height;
    private readonly Vector2[] _places;
    private readonly bool[] _visible;
    private readonly Vector3[] _tint;        // no two LEDs have exactly the same three colours
    private readonly List<Source> _sources = [];
    private readonly float[] _room;
    private readonly float[] _response = new float[9];
    private readonly float[] _light;
    private readonly float[] _noise = new float[1 << 18];
    private readonly byte[] _curve = new byte[4097];
    private Vector3[]? _before;

    /// <summary>One place where the light of an LED reaches the camera from: itself, its glow or a reflection.</summary>
    private sealed record Source(int Led, int[] Pixels, float[] Shares);

    /// <param name="turn">Where the camera stands round the tree in turns: 0 in front, 0.25 on the right.</param>
    /// <param name="distance">From the trunk, in metres.</param>
    /// <param name="eye">Height of the phone above the lowest branches, in metres.</param>
    /// <param name="roll">How far the phone is turned clockwise, in radians.</param>
    public VirtualCamera(VirtualTree tree, float turn, int seed, CameraSettings? settings = null, float distance = 2.75f, float eye = 1.15f, float roll = 0f)
    {
        _settings = settings ?? new CameraSettings();
        _random = new Chance(seed);
        _width = _settings.Width;
        _height = _settings.Height;
        _light = new float[_width * _height * 3];
        int leds = tree.Leds.Count;
        _places = new Vector2[leds];
        _visible = new bool[leds];
        _tint = new Vector3[leds];

        float angle = MathF.Tau * turn;
        var from = new Vector3(distance * MathF.Sin(angle), eye, distance * MathF.Cos(angle));
        Vector3 forward = Vector3.Normalize(new Vector3(0f, tree.Height / 2, 0f) - from);
        Vector3 level = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY)), below = Vector3.Cross(forward, level);
        (float sin, float cos) = MathF.SinCos(roll);
        Vector3 right = cos * level + sin * below, down = cos * below - sin * level;
        Up = new Vector3(right.Y, down.Y, forward.Y);
        float scale = _settings.Focal / 1400f;
        float[] needles = [.. _random.Clouds(_width, _height, 1.5f * scale).Select(v => MathF.Exp(0.5f * v))];

        float[] swayX = _random.Wavy(leds), swayY = _random.Wavy(leds), swayZ = _random.Wavy(leds);

        for (int i = 0; i < leds; ++i)
        {
            Vector3 p = tree.Leds[i] - from + _settings.Sway * new Vector3(swayX[i], swayY[i], swayZ[i]);
            float z = Vector3.Dot(p, forward), x = Vector3.Dot(p, right) / z, y = Vector3.Dot(p, down) / z;
            float bent = _settings.Focal * (1f + _settings.Distortion * (x * x + y * y));
            _places[i] = new Vector2(bent * x + _width / 2f, bent * y + _height / 2f);
            _tint[i] = new Vector3(Spread(0.08f), Spread(0.08f), Spread(0.08f));

            float hidden = tree.Thickness(tree.Leds[i], from) * Spread(0.4f);
            float strength = 0.2f + 0.8f * MathF.Max(Vector3.Dot(tree.Facing[i], Vector3.Normalize(from - tree.Leds[i])), 0f);
            strength *= Spread(0.1f);
            float through = _random.Next() < MathF.Exp(-hidden) ? (_random.Next() < 0.3f ? _random.Next(0.15f, 0.9f) : 1f) : 0f;
            _visible[i] = through * strength >= 0.05f;

            if (through > 0f)
            {
                float jitter = (through < 1f ? 1.2f : 0.4f) * scale;
                AddSpot(i, _places[i] + jitter * new Vector2(_random.Normal(), _random.Normal()), through * strength, needles, scale);
            }
            // The needles round every LED light up a little as well, also if the LED itself is hidden.
            float width = 8f * (1f + 0.5f * MathF.Min(hidden, 5f)) * scale;
            float glow = 0.012f * strength * MathF.Exp(-0.5f * hidden) * (8f * scale / width) * (8f * scale / width) * (through > 0f ? 0.8f : 1f);
            Vector2 centre = _places[i] + width * (through > 0f ? 0.2f : 0.6f) * new Vector2(_random.Normal(), _random.Normal());
            AddGlow(i, centre, glow, width, needles);
        }
        for (int i = (int)MathF.Round(_settings.Reflections * leds); i > 0; --i)
        {
            int led = _random.Below(leds);
            float around = _random.Next(0f, MathF.Tau), away = _random.Next(20f, 120f) * scale;
            AddSpot(led, _places[led] + away * new Vector2(MathF.Cos(around), MathF.Sin(around)), _random.Next(0.02f, 0.15f), needles, scale);
        }

        // How the red, green and blue pixels of this phone react to the three colours of the LEDs.
        ReadOnlySpan<float> mixing = [0f, .6f, .25f, .7f, 0f, 1.2f, .2f, 1f, 0f];
        float[] sensitivity = [Spread(0.15f), Spread(0.15f), Spread(0.15f)];
        for (int i = 0; i < 9; ++i)
        {
            float share = i % 4 == 0 ? 1f : mixing[i] * _settings.Crosstalk * Spread(0.3f);
            _response[i] = share * sensitivity[i % 3];
        }
        _room = MakeRoom(scale);

        for (int i = 0; i < _noise.Length; ++i) _noise[i] = _random.Normal();
        for (int i = 0; i < _curve.Length; ++i)
        {
            // The usual brightness curve, and the slight S the phone makers put on top.
            float v = i / (float)(_curve.Length - 1), s = v <= 0.0031308f ? 12.92f * v : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;
            _curve[i] = (byte)Math.Clamp(MathF.Round(255f * (s - 0.3f * MathF.Sin(MathF.Tau * s) / MathF.Tau)), 0f, 255f);
        }

        float Spread(float width) => MathF.Exp(width * _random.Normal());
    }

    public int Width => _width;
    public int Height => _height;

    /// <summary>The direction "up" as the phone feels it; see <see cref="Mapping.Viewpoint.Up"/>.</summary>
    public Vector3 Up { get; }

    /// <summary>Where an LED would be in the picture if no branch were in the way.</summary>
    public Vector2 PlaceOf(int led) => _places[led];

    /// <summary>Whether the LED itself can be seen, not only its glow.</summary>
    public bool Sees(int led) => _visible[led];

    /// <summary>How the phone was moved for the last picture (<see cref="CameraSettings.Shake"/>).</summary>
    public Movement LastShake { get; private set; } = Movement.None;

    /// <summary>Takes a picture.</summary>
    /// <param name="drive">Red, green and blue of every LED as sent to the string, 0 to 255.</param>
    public void Take(ReadOnlySpan<byte> drive, Photo photo)
    {
        if (drive.Length != 3 * _places.Length) throw new ArgumentException("Three bytes for each LED.", nameof(drive));
        if (photo.Width != _width || photo.Height != _height) throw new ArgumentException("Different size.", nameof(photo));

        var seen = new Vector3[_places.Length];
        for (int i = 0; i < seen.Length; ++i)
        {
            Vector3 c = new Vector3(drive[3 * i], drive[3 * i + 1], drive[3 * i + 2]) * (_settings.Gain / 255f) * _tint[i];
            seen[i] = new Vector3(_response[0] * c.X + _response[1] * c.Y + _response[2] * c.Z,
                _response[3] * c.X + _response[4] * c.Y + _response[5] * c.Z, _response[6] * c.X + _response[7] * c.Y + _response[8] * c.Z);
        }
        if (_settings.Bleed > 0f && _before is not null)
        {
            for (int i = 0; i < seen.Length; ++i) seen[i] = Vector3.Lerp(seen[i], _before[i], _settings.Bleed);
        }
        _before = seen;

        _room.CopyTo(_light, 0);
        foreach (Source source in _sources)
        {
            Vector3 c = seen[source.Led];
            if (c == Vector3.Zero) continue;
            int[] pixels = source.Pixels;
            float[] shares = source.Shares;
            for (int k = 0; k < pixels.Length; ++k)
            {
                int i = pixels[k];
                float s = shares[k];
                _light[i] += s * c.X;
                _light[i + 1] += s * c.Y;
                _light[i + 2] += s * c.Z;
            }
        }

        float[] light = _light;
        if (_settings.Shake > 0f)
        {
            float a = 0.0007f * _settings.Shake * _random.Normal(), cx = _width / 2f, cy = _height / 2f;
            (float sin, float cos) = MathF.SinCos(a);
            float dx = _settings.Shake * _random.Normal(), dy = _settings.Shake * _random.Normal();
            LastShake = new Movement(cos, sin, cx - cos * cx + sin * cy + dx, cy - sin * cx - cos * cy + dy);
            light = Moved(LastShake);
        }
        Develop(light, photo);
    }

    private float[] Moved(Movement m)
    {
        var result = new float[_light.Length];
        // From a place in the moved picture back to where its light comes from.
        float d = m.A * m.A + m.B * m.B;
        Parallel.For(0, _height, y =>
        {
            for (int x = 0; x < _width; ++x)
            {
                float px = x - m.X, py = y - m.Y;
                float u = Math.Clamp((m.A * px + m.B * py) / d, 0f, _width - 1.001f), v = Math.Clamp((m.A * py - m.B * px) / d, 0f, _height - 1.001f);
                int x0 = (int)u, y0 = (int)v, i = 3 * (y0 * _width + x0), to = 3 * (y * _width + x);
                float fx = u - x0, fy = v - y0;
                for (int c = 0; c < 3; ++c)
                {
                    float top = _light[i + c] * (1 - fx) + _light[i + 3 + c] * fx;
                    float bottom = _light[i + 3 * _width + c] * (1 - fx) + _light[i + 3 * _width + 3 + c] * fx;
                    result[to + c] = top * (1 - fy) + bottom * fy;
                }
            }
        });
        return result;
    }

    // Noise, burning out, the brightness curve, and colours stored at half the resolution.
    private void Develop(float[] light, Photo photo)
    {
        byte[] rgb = photo.Rgb;
        int start = _random.Below(_noise.Length);
        float perWell = 1f / _settings.FullWell, dark = ReadNoise * ReadNoise * perWell * perWell;
        Parallel.For(0, (_height + 1) / 2, pair =>
        {
            int first = 2 * pair, end = Math.Min(first + 2, _height);
            for (int y = first; y < end; ++y)
            {
                int row = 3 * y * _width, n = (start + (int)(y * 7919L % _noise.Length)) & (_noise.Length - 1);
                for (int i = row; i < row + 3 * _width; ++i)
                {
                    float v = light[i];
                    v += _noise[n] * MathF.Sqrt(v * perWell + dark);
                    n = (n + 1) & (_noise.Length - 1);
                    rgb[i] = _curve[(int)(Math.Clamp(v, 0f, 1f) * (_curve.Length - 1))];
                }
            }
            for (int x = 0; x < _width; x += 2)
            {
                float cb = 0, cr = 0, count = 0;
                for (int y = first; y < end; ++y)
                {
                    for (int i = x; i < Math.Min(x + 2, _width); ++i)
                    {
                        int p = 3 * (y * _width + i);
                        float luma = Luma(rgb, p);
                        cb += (rgb[p + 2] - luma) * 0.564f;
                        cr += (rgb[p] - luma) * 0.713f;
                        ++count;
                    }
                }
                cb = MathF.Round(cb / count);
                cr = MathF.Round(cr / count);
                for (int y = first; y < end; ++y)
                {
                    for (int i = x; i < Math.Min(x + 2, _width); ++i)
                    {
                        int p = 3 * (y * _width + i);
                        float luma = MathF.Round(Luma(rgb, p));
                        rgb[p] = ToByte(luma + 1.402f * cr);
                        rgb[p + 1] = ToByte(luma - 0.344f * cb - 0.714f * cr);
                        rgb[p + 2] = ToByte(luma + 1.772f * cb);
                    }
                }
            }
        });

        static float Luma(byte[] rgb, int p) => 0.299f * rgb[p] + 0.587f * rgb[p + 1] + 0.114f * rgb[p + 2];
        static byte ToByte(float v) => (byte)Math.Clamp(v + 0.5f, 0f, 255f);
    }

    private void AddSpot(int led, Vector2 at, float strength, float[] needles, float scale) => Add(led, at, 20f * scale, (r2, needle) =>
    {
        // A sharp point and the wide, weak ring that every lens draws round a bright one.
        float r = r2 / (scale * scale);
        return strength * (MathF.Exp(-r / (2 * Peak * Peak)) + 0.03f * MathF.Pow(1f + r / 25f, -1.5f) * (0.5f + 0.5f * needle));
    }, needles);

    private void AddGlow(int led, Vector2 at, float strength, float width, float[] needles)
    {
        const float faintest = 1e-4f;
        if (strength <= faintest) return;
        float reach = width * MathF.Min(MathF.Sqrt(2f * MathF.Log(strength / faintest)), 3f);
        Add(led, at, reach, (r2, needle) => strength * MathF.Exp(-r2 / (2 * width * width)) * needle, needles);
    }

    private void Add(int led, Vector2 at, float reach, Func<float, float, float> share, float[] needles)
    {
        int x0 = Math.Max((int)(at.X - reach), 0), x1 = Math.Min((int)(at.X + reach) + 1, _width - 1);
        int y0 = Math.Max((int)(at.Y - reach), 0), y1 = Math.Min((int)(at.Y + reach) + 1, _height - 1);
        var pixels = new List<int>();
        var shares = new List<float>();
        for (int y = y0; y <= y1; ++y)
        {
            for (int x = x0; x <= x1; ++x)
            {
                float r2 = (x - at.X) * (x - at.X) + (y - at.Y) * (y - at.Y);
                if (r2 > reach * reach) continue;
                pixels.Add(3 * (y * _width + x));
                shares.Add(share(r2, needles[y * _width + x]));
            }
        }
        if (pixels.Count > 0) _sources.Add(new Source(led, [.. pixels], [.. shares]));
    }

    // A dim room: foliage, a wall behind it, and a few small lamps or their reflections.
    private float[] MakeRoom(float scale)
    {
        float[] clouds = _random.Clouds(_width, _height, 6f * scale);
        var room = new float[_width * _height * 3];
        for (int y = 0; y < _height; ++y)
        {
            for (int x = 0; x < _width; ++x)
            {
                bool tree = MathF.Abs(x - _width / 2f) < (y - 0.05f * _height) * 0.33f;
                float v = _settings.Room * (tree ? 1f : 0.7f) * MathF.Exp(0.5f * clouds[y * _width + x]);
                int i = 3 * (y * _width + x);
                room[i] = 0.7f * v;
                room[i + 1] = v;
                room[i + 2] = 0.7f * v;
            }
        }
        for (int lamp = 0; lamp < 6; ++lamp)
        {
            float strength = _settings.Room * _random.Next(10f, 100f), cx = _random.Next(0.2f, 0.8f) * _width, cy = _random.Next(0.2f, 0.8f) * _height;
            int reach = (int)(8 * scale) + 1;
            for (int y = Math.Max((int)cy - reach, 0); y <= Math.Min((int)cy + reach, _height - 1); ++y)
            {
                for (int x = Math.Max((int)cx - reach, 0); x <= Math.Min((int)cx + reach, _width - 1); ++x)
                {
                    float v = strength * MathF.Exp(-((x - cx) * (x - cx) + (y - cy) * (y - cy)) / (8f * scale * scale));
                    for (int c = 0; c < 3; ++c) room[3 * (y * _width + x) + c] += v;
                }
            }
        }
        return room;
    }
}
