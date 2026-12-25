namespace Luminance.Core.Films;

/// <summary>
/// A picture from outside that is to become a film: four bytes per pixel, row by row from the top, for red, green
/// and blue on the usual (sRGB) brightness curve and for how opaque the pixel is.
/// </summary>
public sealed class Artwork
{
    /// <summary>Pixels a picture may have at most: 16 million need 64 MB while it is being read.</summary>
    public const int MaxPixels = 16 << 20;

    public Artwork(int width, int height, byte[] rgba)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfNotEqual(rgba.Length, checked(4 * width * height), nameof(rgba));
        (Width, Height, Rgba) = (width, height, rgba);
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Rgba { get; }
}

/// <summary>One picture of an animation.</summary>
public readonly record struct ArtworkFrame(Artwork Picture, int Milliseconds);
