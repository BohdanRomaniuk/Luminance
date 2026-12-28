using Luminance.Core.Imaging;

namespace Luminance.App.Controls;

/// <summary>Shows a photo, for the demonstration in place of the camera.</summary>
public sealed class PhotoView : PixelView
{
    private byte[] _pixels = [];
    private Photo? _photo;

    public void Show(Photo photo)
    {
        _photo = photo;
        Refresh();
    }

    protected internal override ReadOnlySpan<byte> Paint(int width, int height)
    {
        if (_photo is not { } photo) return default;
        if (_pixels.Length != 4 * width * height) _pixels = new byte[4 * width * height];
        // As large as possible without cutting anything off.
        float scale = Math.Max(photo.Width / (float)width, photo.Height / (float)height);
        float left = (photo.Width - scale * width) / 2, top = (photo.Height - scale * height) / 2;
        for (int y = 0, i = 0; y < height; ++y)
        {
            int fromY = (int)(top + (y + 0.5f) * scale);
            for (int x = 0; x < width; ++x, i += 4)
            {
                int fromX = (int)(left + (x + 0.5f) * scale), j = 3 * (fromY * photo.Width + fromX);
                bool inside = fromX >= 0 && fromY >= 0 && fromX < photo.Width && fromY < photo.Height;
                (_pixels[i], _pixels[i + 1], _pixels[i + 2], _pixels[i + 3]) = inside ? (photo.Rgb[j], photo.Rgb[j + 1], photo.Rgb[j + 2], (byte)255) : ((byte)13, (byte)18, (byte)22, (byte)255);
            }
        }
        return _pixels;
    }
}
