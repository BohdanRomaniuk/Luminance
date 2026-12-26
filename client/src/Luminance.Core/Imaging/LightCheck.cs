using System.Numerics;
using System.Runtime.InteropServices;

namespace Luminance.Core.Imaging;

/// <summary>Tells from single photos whether the LEDs shine, and whether they shine too brightly or too faintly.</summary>
public static class LightCheck
{
    private const int Clearly = 50;          // steps of 255 between the photos that noise does not reach
    private const float Faint = 0.25f;       // of the light a pixel can take
    private const float Broad = 40f;         // burnt out pixels of one LED at the usual focal length
    private const int Square = 16;           // pixels
    private const int Around = 2;            // squares in each direction; so far a hand may move between two photos
    private const int EnoughSquares = 5;     // that light up: more than some device in the room that blinks

    /// <summary>Whether something shines in a photo that was dark in the one before.</summary>
    /// <remarks>
    /// No hand is quite steady. When the edge of a window moves by a single pixel, more pixels become bright than a
    /// few LEDs would light up. So squares are counted, and only those brighter than everything near them was before.
    /// </remarks>
    public static bool Shines(Photo dark, Photo photo)
    {
        if (dark.Width != photo.Width || dark.Height != photo.Height) throw new ArgumentException("Pictures of different sizes.", nameof(photo));
        int columns = (photo.Width + Square - 1) / Square, rows = (photo.Height + Square - 1) / Square, found = 0;
        byte[] before = Brightest(dark, columns, rows), now = Brightest(photo, columns, rows);
        for (int row = 0; row < rows; ++row)
        {
            for (int column = 0; column < columns; ++column)
            {
                if (IsNew(column, row, 0) || IsNew(column, row, 1) || IsNew(column, row, 2)) ++found;
            }
        }
        return found >= EnoughSquares;

        bool IsNew(int column, int row, int color)
        {
            int limit = now[3 * (row * columns + column) + color] - Clearly;
            if (before[3 * (row * columns + column) + color] >= limit) return false;    // nearly always
            for (int r = Math.Max(row - Around, 0); r <= Math.Min(row + Around, rows - 1); ++r)
            {
                for (int c = Math.Max(column - Around, 0); c <= Math.Min(column + Around, columns - 1); ++c)
                {
                    if (before[3 * (r * columns + c) + color] >= limit) return false;
                }
            }
            return true;
        }
    }

    /// <summary>The brightest red, green and blue in each square of a photo.</summary>
    private static byte[] Brightest(Photo photo, int columns, int rows)
    {
        var squares = new byte[3 * columns * rows];
        Span<byte> strip = new byte[3 * photo.Width];
        for (int row = 0; row < rows; ++row)
        {
            // First of every column of the strip, for many pixels at once: the next frame of the camera will not wait.
            strip.Clear();
            for (int y = row * Square; y < Math.Min((row + 1) * Square, photo.Height); ++y)
            {
                ReadOnlySpan<byte> line = photo.Rgb.AsSpan(y * strip.Length, strip.Length);
                Span<Vector<byte>> most = MemoryMarshal.Cast<byte, Vector<byte>>(strip);
                ReadOnlySpan<Vector<byte>> values = MemoryMarshal.Cast<byte, Vector<byte>>(line);
                for (int i = 0; i < most.Length; ++i) most[i] = Vector.Max(most[i], values[i]);
                for (int i = most.Length * Vector<byte>.Count; i < strip.Length; ++i) strip[i] = Math.Max(strip[i], line[i]);
            }
            for (int x = 0; x < photo.Width; ++x)
            {
                int square = 3 * (row * columns + x / Square);
                for (int k = 0; k < 3; ++k) squares[square + k] = Math.Max(squares[square + k], strip[3 * x + k]);
            }
        }
        return squares;
    }

    /// <summary>
    /// The part of the photos that holds the tree, with room for a hand that is not quite steady. The
    /// rest need not be kept and searched.
    /// </summary>
    public static PhotoArea AreaOfTree(Photo dark, Photo lit)
    {
        var x = new List<float>();
        var y = new List<float>();
        foreach (Spot spot in SpotFinder.FindInFrame(lit, most: 2000))
        {
            int i = 3 * ((int)spot.Y * lit.Width + (int)spot.X);
            if (!Enumerable.Range(i, 3).Any(k => lit.Rgb[k] - dark.Rgb[k] > Clearly / 2)) continue;    // a lamp in the room
            x.Add(spot.X);
            y.Add(spot.Y);
        }
        if (x.Count < 10) return new PhotoArea(0, 0, lit.Width, lit.Height);
        x.Sort();
        y.Sort();

        // One in a hundred may be a reflection far away from the tree.
        int stray = x.Count / 100;
        (float left, float right, float top, float bottom) = (x[stray], x[^(1 + stray)], y[stray], y[^(1 + stray)]);
        float room = Math.Max(0.12f * Math.Max(right - left, bottom - top), 0.03f * lit.Height);
        int fromX = Math.Max((int)(left - room), 0), toX = Math.Min((int)(right + room), lit.Width);
        int fromY = Math.Max((int)(top - room), 0), toY = Math.Min((int)(bottom + room), lit.Height);
        return new PhotoArea(fromX, fromY, toX - fromX, toY - fromY);
    }

    /// <summary>
    /// By what factor the LEDs should become brighter or darker; 1 if they are right. In a burnt
    /// out spot red, green and blue look the same, and only its edge still tells the colour. Too
    /// faint a spot drowns in the noise. In between there is much room: the LEDs in front may be
    /// burnt out in the middle.
    /// </summary>
    /// <param name="photo">With all LEDs in the same colour.</param>
    /// <param name="focal">Focal length in pixels: the same LED is larger in a larger picture.</param>
    public static float Correction(Photo photo, float focal)
    {
        List<Spot> spots = SpotFinder.FindInFrame(photo);
        if (spots.Count == 0) return 4f;
        spots.RemoveRange(Math.Max(spots.Count / 4, Math.Min(spots.Count, 5)), spots.Count - Math.Max(spots.Count / 4, Math.Min(spots.Count, 5)));

        float scale = Math.Max(focal / 1400f, 0.3f);
        int reach = (int)MathF.Ceiling(9f * scale);
        var burnt = new List<int>();
        var highest = new List<float>();
        foreach (Spot spot in spots)
        {
            int count = 0;
            byte most = 0;
            for (int y = Math.Max((int)spot.Y - reach, 0); y <= Math.Min((int)spot.Y + reach, photo.Height - 1); ++y)
            {
                for (int x = Math.Max((int)spot.X - reach, 0); x <= Math.Min((int)spot.X + reach, photo.Width - 1); ++x)
                {
                    int i = 3 * (y * photo.Width + x);
                    byte v = Math.Max(photo.Rgb[i], Math.Max(photo.Rgb[i + 1], photo.Rgb[i + 2]));
                    most = Math.Max(most, v);
                    if (v >= Photo.BurntOut) ++count;
                }
            }
            burnt.Add(count);
            highest.Add(Photo.Linear[most]);
        }
        burnt.Sort();
        highest.Sort();
        float area = burnt[burnt.Count / 2] / (scale * scale), peak = highest[highest.Count / 2];
        if (area > Broad) return area > 2.2f * Broad ? 0.25f : 0.5f;
        return peak < Faint ? Math.Clamp(0.7f / Math.Max(peak, 0.01f), 1.5f, 4f) : 1f;
    }
}
