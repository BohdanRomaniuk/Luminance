namespace Luminance.Core.Imaging;

/// <summary>A rectangle in a photo.</summary>
public readonly record struct PhotoArea(int X, int Y, int Width, int Height);

/// <summary>
/// One frame of the camera, upright, as the phone delivers it: a byte each for red, green and blue,
/// on the usual (sRGB) brightness curve.
/// </summary>
public sealed class Photo
{
    public Photo(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        Width = width;
        Height = height;
        Rgb = new byte[width * height * 3];
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>Row by row from the top, three bytes per pixel.</summary>
    public byte[] Rgb { get; }

    public void CopyFrom(Photo other)
    {
        if (other.Width != Width || other.Height != Height) throw new ArgumentException("Different size.", nameof(other));
        other.Rgb.CopyTo(Rgb, 0);
    }

    /// <summary>A part of this photo.</summary>
    /// <returns><paramref name="reuse"/> if it has the right size, otherwise a new photo.</returns>
    public Photo Cut(PhotoArea area, Photo? reuse = null)
    {
        Photo part = reuse is not null && reuse.Width == area.Width && reuse.Height == area.Height ? reuse : new Photo(area.Width, area.Height);
        int rowBytes = 3 * area.Width;
        for (int y = 0; y < area.Height; ++y)
            Rgb.AsSpan(3 * ((area.Y + y) * Width + area.X), rowBytes).CopyTo(part.Rgb.AsSpan(y * rowBytes, rowBytes));
        return part;
    }

    /// <summary>
    /// Takes over a frame of four bytes per pixel (red, green, blue, unused) and turns it upright.
    /// </summary>
    /// <param name="rowBytes">Bytes from one row to the next, often more than the width needs.</param>
    /// <param name="rotation">Turn clockwise that makes the picture upright: 0, 90, 180 or 270.</param>
    /// <returns><paramref name="reuse"/> if it has the right size, otherwise a new photo.</returns>
    public static Photo FromRgba(ReadOnlySpan<byte> pixels, int width, int height, int rowBytes, int rotation, Photo? reuse = null)
    {
        bool lying = rotation is 90 or 270;
        int w = lying ? height : width, h = lying ? width : height;
        Photo photo = reuse is not null && reuse.Width == w && reuse.Height == h ? reuse : new Photo(w, h);
        byte[] rgb = photo.Rgb;

        // Where the first pixel of the upright picture is found, and how to get to the next one.
        (int start, int right, int down) = rotation switch
        {
            0 => (0, 4, rowBytes),
            90 => ((height - 1) * rowBytes, -rowBytes, 4),
            180 => ((height - 1) * rowBytes + (width - 1) * 4, -4, -rowBytes),
            270 => ((width - 1) * 4, rowBytes, -4),
            _ => throw new ArgumentOutOfRangeException(nameof(rotation)),
        };
        int to = 0;
        for (int y = 0; y < h; ++y)
        {
            int from = start + y * down;
            for (int x = 0; x < w; ++x, from += right, to += 3)
            {
                rgb[to] = pixels[from];
                rgb[to + 1] = pixels[from + 1];
                rgb[to + 2] = pixels[from + 2];
            }
        }
        return photo;
    }

    /// <summary>Light for each value of a byte, 0 to 1: undoes the brightness curve.</summary>
    internal static readonly float[] Linear = [.. Enumerable.Range(0, 256).Select(v =>
    {
        float s = v / 255f;
        return s <= 0.04045f ? s / 12.92f : MathF.Pow((s + 0.055f) / 1.055f, 2.4f);
    })];

    /// <summary>From this value on a pixel counts as burnt out: its colour can no longer be trusted.</summary>
    internal const byte BurntOut = 250;
}
