using System.Buffers.Binary;

namespace Luminance.Core.Films;

/// <summary>
/// Reads the pictures of a GIF file one after the other, put together as a browser shows them. The decoders of the
/// phones only give the first one.
/// </summary>
public static class GifReader
{
    private const int UsualMilliseconds = 100;

    public static bool IsGif(ReadOnlySpan<byte> file) => file.StartsWith("GIF87a"u8) || file.StartsWith("GIF89a"u8);

    /// <exception cref="InvalidDataException">Not a GIF, or one without a picture. A file that is cut off gives the
    /// pictures up to there.</exception>
    public static IEnumerable<ArtworkFrame> Read(byte[] file)
    {
        if (!IsGif(file) || file.Length < 13) throw new InvalidDataException("Not a GIF file.");
        return ReadFrames(file);
    }

    private static IEnumerable<ArtworkFrame> ReadFrames(byte[] file)
    {
        int width = Number(file, 6), height = Number(file, 8), at = 13;
        if (width == 0 || height == 0 || (long)width * height > Artwork.MaxPixels) throw new InvalidDataException("The GIF file has an impossible size.");
        byte[] shared = Colors(file, file[10], ref at), canvas = new byte[4 * width * height];
        (int Milliseconds, int Transparent, int Disposal) next = (UsualMilliseconds, -1, 0);
        bool any = false;

        while (at < file.Length)
        {
            byte kind = file[at++];
            if (kind == 0x21 && at + 6 < file.Length && file[at] == 0xF9 && file[at + 1] == 4)
            {
                // How the next picture is to be shown. Browsers show very short times as a tenth of a second.
                int flags = file[at + 2], hundredths = Number(file, at + 3);
                next = (hundredths < 2 ? UsualMilliseconds : 10 * hundredths, (flags & 1) != 0 ? file[at + 5] : -1, (flags >> 2) & 7);
                at = AfterBlocks(file, at + 1);
            }
            else if (kind == 0x21)
            {
                at = AfterBlocks(file, at + 1);    // a comment, or the number of repetitions
            }
            else if (kind == 0x2C && at + 9 < file.Length)
            {
                var area = (X: Number(file, at), Y: Number(file, at + 2), Width: Number(file, at + 4), Height: Number(file, at + 6));
                byte flags = file[at + 8];
                at += 9;
                byte[] own = Colors(file, flags, ref at), colors = own.Length > 0 ? own : shared;
                byte[]? before = next.Disposal == 3 ? [.. canvas] : null;
                if ((long)area.Width * area.Height > Artwork.MaxPixels) break;
                byte[] numbers = Unpack(file, ref at, area.Width * area.Height, out int count);
                Draw(canvas, width, height, area, numbers, count, (flags & 0x40) != 0, colors, next.Transparent);
                any = true;
                yield return new ArtworkFrame(new Artwork(width, height, [.. canvas]), next.Milliseconds);

                if (next.Disposal == 2) Clear(canvas, width, height, area);
                if (before is not null) canvas = before;
                next = (UsualMilliseconds, -1, 0);
            }
            else
            {
                break;    // the end, or damage
            }
        }
        if (!any) throw new InvalidDataException("The GIF file has no picture.");
    }

    private static int Number(byte[] file, int at) => BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at));

    /// <summary>A table of colours, if the flags say that there is one.</summary>
    private static byte[] Colors(byte[] file, byte flags, ref int at)
    {
        if ((flags & 0x80) == 0) return [];
        int length = Math.Min(3 * (2 << (flags & 7)), file.Length - at);
        byte[] colors = file[at..(at + length)];
        at += length;
        return colors;
    }

    /// <summary>The place after a chain of blocks, each of which begins with its length.</summary>
    private static int AfterBlocks(byte[] file, int at)
    {
        while (at < file.Length && file[at] != 0) at += 1 + file[at];
        return at + 1;
    }

    private static void Clear(byte[] canvas, int width, int height, (int X, int Y, int Width, int Height) area)
    {
        int length = Math.Min(area.Width, width - area.X);
        for (int y = area.Y; y < Math.Min(area.Y + area.Height, height) && length > 0; ++y) canvas.AsSpan(4 * (y * width + area.X), 4 * length).Clear();
    }

    private static void Draw(byte[] canvas, int width, int height, (int X, int Y, int Width, int Height) area, byte[] numbers, int count,
        bool interlaced, byte[] colors, int transparent)
    {
        for (int row = 0, from = 0; row < area.Height; ++row)
        {
            int y = area.Y + (interlaced ? Interlaced(row, area.Height) : row);
            for (int x = area.X; x < area.X + area.Width; ++x, ++from)
            {
                if (from >= count) return;
                int number = numbers[from];
                if (number == transparent || 3 * number + 2 >= colors.Length || x >= width || y >= height) continue;
                int to = 4 * (y * width + x);
                (canvas[to], canvas[to + 1], canvas[to + 2], canvas[to + 3]) = (colors[3 * number], colors[3 * number + 1], colors[3 * number + 2], 255);
            }
        }
    }

    /// <summary>The rows of an interlaced picture come in four passes: every 8th, those half-way between, and so on.</summary>
    private static int Interlaced(int row, int height)
    {
        foreach ((int start, int step) in new[] { (0, 8), (4, 8), (2, 4), (1, 2) })
        {
            int rows = (height - start + step - 1) / step;
            if (row < rows) return start + row * step;
            row -= rows;
        }
        return height;
    }

    /// <summary>Undoes the compression (LZW with codes of growing length).</summary>
    private static byte[] Unpack(byte[] file, ref int at, int most, out int count)
    {
        var numbers = new byte[most];
        count = 0;
        int smallest = at < file.Length ? file[at++] : 0;
        int start = at;
        at = AfterBlocks(file, start);
        if (smallest is < 1 or > 8) return numbers;

        int clear = 1 << smallest, end = clear + 1, free = clear + 2, bits = smallest + 1, previous = -1;
        var before = new short[4096];
        var last = new byte[4096];
        var stack = new byte[4097];
        for (int i = 0; i < clear; ++i) last[i] = (byte)i;
        byte first = 0;

        int read = start, left = 0, waiting = 0, buffer = 0;
        while (count < most)
        {
            while (waiting < bits)
            {
                if (left == 0)
                {
                    if (read >= file.Length || file[read] == 0) return numbers;
                    left = file[read++];
                }
                if (read >= file.Length) return numbers;
                buffer |= file[read++] << waiting;
                --left;
                waiting += 8;
            }
            int code = buffer & ((1 << bits) - 1);
            buffer >>= bits;
            waiting -= bits;

            if (code == clear)
            {
                (free, bits, previous) = (clear + 2, smallest + 1, -1);
                continue;
            }
            if (code == end || code > free || (previous < 0 && code >= clear)) return numbers;

            int depth = 0, walk = code;
            if (code == free)
            {
                stack[depth++] = first;    // the code that is only just being defined
                walk = previous;
            }
            while (walk >= clear)
            {
                stack[depth++] = last[walk];
                walk = before[walk];
            }
            first = last[walk];
            stack[depth++] = first;
            while (depth > 0 && count < most) numbers[count++] = stack[--depth];

            if (previous >= 0 && free < 4096)
            {
                before[free] = (short)previous;
                last[free] = first;
                if (++free == 1 << bits && bits < 12) ++bits;
            }
            previous = code;
        }
        return numbers;
    }
}
