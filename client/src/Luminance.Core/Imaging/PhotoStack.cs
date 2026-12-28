using Luminance.Core.Code;

namespace Luminance.Core.Imaging;

/// <summary>
/// The pictures of a view laid on top of each other, with the light of the room taken away.
/// </summary>
/// <remarks>
/// If the phone rested, the light of the room is the dark picture. If it was held by hand, the dark
/// picture cannot be brought into line; then it is the darkest value every place ever had. That
/// works because in every word of the code every colour is missing at least twice.
/// </remarks>
internal sealed class PhotoStack
{
    private static readonly int[] Radii = [3, 5, 8, 12];
    private const int EnoughPixels = 8;

    private readonly IReadOnlyList<Photo> _photos;
    private readonly Movement[]? _movements;
    private readonly bool[] _burntOut;
    private readonly int _width, _height;

    /// <param name="movements">Where the pictures lie; null if the phone rested.</param>
    public PhotoStack(IReadOnlyList<Photo> photos, Movement[]? movements)
    {
        _photos = photos;
        _movements = movements;
        _width = photos[0].Width;
        _height = photos[0].Height;
        Light = new float[_width * _height];
        Room = new float[_width * _height];
        _burntOut = new bool[_width * _height];
        Parallel.For(0, _height, AddRow);
    }

    /// <summary>Mean brightness of the 15 lit pictures without the light of the room.</summary>
    public float[] Light { get; }

    /// <summary>The light of the room.</summary>
    public float[] Room { get; }

    private void AddRow(int y)
    {
        Span<float> light = Light.AsSpan(y * _width, _width), room = Room.AsSpan(y * _width, _width);
        Span<bool> burntOut = _burntOut.AsSpan(y * _width, _width);
        float[] linear = Photo.Linear;
        if (_movements is null)
        {
            for (int p = 0; p < _photos.Count; ++p)
            {
                ReadOnlySpan<byte> rgb = _photos[p].Rgb.AsSpan(3 * y * _width, 3 * _width);
                for (int x = 0; x < light.Length; ++x)
                {
                    byte r = rgb[3 * x], g = rgb[3 * x + 1], b = rgb[3 * x + 2];
                    float sum = linear[r] + linear[g] + linear[b];
                    if (p == 0) room[x] = sum; else light[x] += sum;
                    if (r >= Photo.BurntOut || g >= Photo.BurntOut || b >= Photo.BurntOut) burntOut[x] = true;
                }
            }
        }
        else
        {
            Span<float> darkest = stackalloc float[3], color = stackalloc float[3];
            for (int x = 0; x < light.Length; ++x)
            {
                darkest.Fill(float.MaxValue);
                float sum = 0;
                for (int p = 1; p < _photos.Count; ++p)
                {
                    if (!Between(p, x, y, color)) burntOut[x] = true;
                    for (int c = 0; c < 3; ++c)
                    {
                        sum += color[c];
                        if (color[c] < darkest[c]) darkest[c] = color[c];
                    }
                }
                light[x] = sum;
                room[x] = darkest[0] + darkest[1] + darkest[2];
            }
        }
        for (int x = 0; x < light.Length; ++x) light[x] = light[x] * (1f / (ScanSeries.Pictures - 1)) - room[x];
    }

    /// <summary>
    /// The colour of a moved picture at a place of the reference picture, blended from four pixels.
    /// </summary>
    /// <returns>False if one of them is burnt out.</returns>
    private bool Between(int picture, float x, float y, Span<float> color)
    {
        (float u, float v) = _movements![picture].Apply(x, y);
        u = Math.Clamp(u, 0, _width - 1.001f);
        v = Math.Clamp(v, 0, _height - 1.001f);
        int x0 = (int)u, y0 = (int)v;
        float fx = u - x0, fy = v - y0;
        byte[] rgb = _photos[picture].Rgb;
        int a = 3 * (y0 * _width + x0), b = a + 3 * _width;
        bool usable = true;
        for (int c = 0; c < 3; ++c)
        {
            byte p = rgb[a + c], q = rgb[a + 3 + c], r = rgb[b + c], s = rgb[b + 3 + c];
            float top = Photo.Linear[p] * (1 - fx) + Photo.Linear[q] * fx, bottom = Photo.Linear[r] * (1 - fx) + Photo.Linear[s] * fx;
            color[c] = top * (1 - fy) + bottom * fy;
            usable &= p < Photo.BurntOut && q < Photo.BurntOut && r < Photo.BurntOut && s < Photo.BurntOut;
        }
        return usable;
    }

    /// <summary>
    /// The colour of a spot in the 15 lit pictures (<see cref="SpotColors.Values"/> numbers). The middle of a
    /// near LED is burnt out, and its colour there is only white. Then the ring of light round it
    /// tells the colour: the circle grows until it holds enough usable pixels.
    /// </summary>
    public float[] ColorsAt(Spot spot)
    {
        var sum = new float[SpotColors.Values];
        int cx = (int)MathF.Round(spot.X), cy = (int)MathF.Round(spot.Y);
        foreach (int radius in Radii)
        {
            bool last = radius == Radii[^1];
            int usable = CountUsable(spot, cx, cy, radius);
            if (usable < EnoughPixels && !last) continue;
            bool burntOutToo = usable < EnoughPixels;    // nothing better: the colour may still be right

            float weights = 0;
            Span<float> room = stackalloc float[3], color = stackalloc float[3];
            Span<float> here = stackalloc float[SpotColors.Values];
            for (int y = Math.Max(cy - radius, 0); y <= Math.Min(cy + radius, _height - 1); ++y)
            {
                for (int x = Math.Max(cx - radius, 0); x <= Math.Min(cx + radius, _width - 1); ++x)
                {
                    if (!Inside(spot, x, y, radius)) continue;
                    int i = y * _width + x;
                    float weight = MathF.Max(Light[i], 0);
                    if (weight <= 0 || (_burntOut[i] && !burntOutToo)) continue;
                    weights += weight;

                    room.Fill(float.MaxValue);
                    if (_movements is null)
                    {
                        byte[] dark = _photos[0].Rgb;
                        for (int c = 0; c < 3; ++c) room[c] = Photo.Linear[dark[3 * i + c]];
                    }
                    for (int p = 1; p < _photos.Count; ++p)
                    {
                        if (_movements is null)
                        {
                            byte[] rgb = _photos[p].Rgb;
                            for (int c = 0; c < 3; ++c) color[c] = Photo.Linear[rgb[3 * i + c]];
                        }
                        else
                        {
                            Between(p, x, y, color);
                            for (int c = 0; c < 3; ++c) room[c] = MathF.Min(room[c], color[c]);
                        }
                        color.CopyTo(here[(3 * (p - 1))..]);
                    }
                    for (int k = 0; k < sum.Length; ++k) sum[k] += weight * (here[k] - room[k % 3]);
                }
            }
            if (weights > 0)
            {
                for (int k = 0; k < sum.Length; ++k) sum[k] /= weights;
            }
            break;
        }
        return sum;
    }

    private int CountUsable(Spot spot, int cx, int cy, int radius)
    {
        int count = 0;
        for (int y = Math.Max(cy - radius, 0); y <= Math.Min(cy + radius, _height - 1); ++y)
        {
            for (int x = Math.Max(cx - radius, 0); x <= Math.Min(cx + radius, _width - 1); ++x)
            {
                int i = y * _width + x;
                if (Inside(spot, x, y, radius) && !_burntOut[i] && Light[i] > 0) ++count;
            }
        }
        return count;
    }

    private static bool Inside(Spot spot, int x, int y, int radius)
    {
        float dx = x - spot.X, dy = y - spot.Y;
        return dx * dx + dy * dy <= (radius + 0.3f) * (radius + 0.3f);
    }
}
