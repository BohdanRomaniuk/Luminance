using System.Buffers.Binary;
using System.IO.Compression;

namespace Luminance.Core.Imaging;

/// <summary>
/// Writes photos as PNG files, without any loss and without the help of the operating system, and reads such
/// files again. It only knows the kind of PNG it writes itself: three bytes per pixel, not interlaced.
/// </summary>
public static class Png
{
    private const int Pixel = 3;
    private static readonly byte[] Signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly uint[] CrcTable = [.. Enumerable.Range(0, 256).Select(i =>
    {
        uint c = (uint)i;
        for (int bit = 0; bit < 8; ++bit) c = (c & 1) != 0 ? (c >> 1) ^ 0xedb88320 : c >> 1;
        return c;
    })];

    public static void Write(Photo photo, Stream to)
    {
        int rowBytes = photo.Width * Pixel;
        using var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            // Each byte as its difference to the pixel on the left: dark areas become zeros.
            var row = new byte[1 + rowBytes];
            row[0] = 1;
            for (int y = 0; y < photo.Height; ++y)
            {
                ReadOnlySpan<byte> pixels = photo.Rgb.AsSpan(y * rowBytes, rowBytes);
                for (int x = 0; x < rowBytes; ++x) row[1 + x] = (byte)(pixels[x] - (x >= Pixel ? pixels[x - Pixel] : 0));
                zip.Write(row);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, photo.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), photo.Height);
        (header[8], header[9]) = (8, 2);    // bits per colour, and red, green, blue
        to.Write(Signature);
        WriteChunk(to, "IHDR"u8, header);
        WriteChunk(to, "IDAT"u8, packed.GetBuffer().AsSpan(0, (int)packed.Length));
        WriteChunk(to, "IEND"u8, []);
    }

    /// <exception cref="InvalidDataException">Not a PNG, or a kind that <see cref="Write"/> does not make.</exception>
    public static Photo Read(Stream from)
    {
        var start = new byte[8];
        from.ReadExactly(start);
        if (!start.AsSpan().SequenceEqual(Signature)) throw new InvalidDataException("Not a PNG file.");

        Photo? photo = null;
        using var packed = new MemoryStream();
        while (true)
        {
            from.ReadExactly(start);
            int length = BinaryPrimitives.ReadInt32BigEndian(start);
            if (length is < 0 or > 100_000_000) throw new InvalidDataException("The PNG file is damaged.");
            var data = new byte[length + 4];
            from.ReadExactly(data);
            ReadOnlySpan<byte> kind = start.AsSpan(4), content = data.AsSpan(0, length);
            if (kind.SequenceEqual("IHDR"u8))
            {
                if (length != 13 || content[8] != 8 || content[9] != 2 || content[12] != 0) throw new InvalidDataException("Another kind of PNG.");
                int width = BinaryPrimitives.ReadInt32BigEndian(content), height = BinaryPrimitives.ReadInt32BigEndian(content[4..]);
                if (width is < 1 or > 10_000 || height is < 1 or > 10_000) throw new InvalidDataException("The PNG file is damaged.");
                photo = new Photo(width, height);
            }
            else if (kind.SequenceEqual("IDAT"u8)) packed.Write(content);
            else if (kind.SequenceEqual("IEND"u8)) break;
        }
        if (photo is null) throw new InvalidDataException("The PNG file is damaged.");

        packed.Position = 0;
        using var zip = new ZLibStream(packed, CompressionMode.Decompress);
        int rowBytes = photo.Width * Pixel;
        for (int y = 0; y < photo.Height; ++y)
        {
            int filter = zip.ReadByte();
            Span<byte> row = photo.Rgb.AsSpan(y * rowBytes, rowBytes);
            zip.ReadExactly(row);
            ReadOnlySpan<byte> above = y > 0 ? photo.Rgb.AsSpan((y - 1) * rowBytes, rowBytes) : [];
            for (int x = 0; x < rowBytes; ++x)
            {
                int left = x >= Pixel ? row[x - Pixel] : 0, up = y > 0 ? above[x] : 0, corner = x >= Pixel && y > 0 ? above[x - Pixel] : 0;
                row[x] += filter switch
                {
                    0 => 0,
                    1 => (byte)left,
                    2 => (byte)up,
                    3 => (byte)((left + up) / 2),
                    4 => (byte)Nearest(left, up, corner),
                    _ => throw new InvalidDataException("The PNG file is damaged."),
                };
            }
        }
        return photo;
    }

    private static int Nearest(int left, int up, int corner)
    {
        int toLeft = Math.Abs(up - corner), toUp = Math.Abs(left - corner), toCorner = Math.Abs(left + up - 2 * corner);
        return toLeft <= toUp && toLeft <= toCorner ? left : toUp <= toCorner ? up : corner;
    }

    private static void WriteChunk(Stream to, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        to.Write(number);
        to.Write(kind);
        to.Write(data);
        uint crc = uint.MaxValue;
        foreach (byte b in kind) crc = CrcTable[(crc ^ b) & 255] ^ (crc >> 8);
        foreach (byte b in data) crc = CrcTable[(crc ^ b) & 255] ^ (crc >> 8);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        to.Write(number);
    }
}
