using System.Buffers.Binary;
using Luminance.Core.Effects;

namespace Luminance.Core.Films;

/// <summary>One picture of a film.</summary>
/// <param name="Milliseconds">How long it is shown.</param>
/// <param name="Points">Row by row from the top left: 0 is the ground of the effect, 1 the first colour of the film.</param>
public sealed record FilmFrame(int Milliseconds, byte[] Points);

/// <summary>
/// A picture of the user's own, still or moving: a small raster with up to 255 colours that is laid on the
/// tree like the built-in pictures. It knows nothing of the LEDs, so it stays right when the tree is scanned
/// again. The file format is described in docs/protocol.md.
/// </summary>
public sealed class Film
{
    /// <summary>Points in a row or a column: finer than any string of 600 LEDs can show.</summary>
    public const int MaxSide = 32;
    public const int MaxColors = 255, MaxFrames = 1000;
    public const int MinMilliseconds = 10, MaxMilliseconds = 65535;

    /// <summary>The controller has a film in its memory as a whole while it shows it.</summary>
    public const int MaxFileSize = 32 * 1024;

    /// <summary>Places for films in the controller.</summary>
    public const int Slots = 16;

    private const int HeaderSize = 16;
    private readonly LightColor[] _colors;
    private readonly int _duration;

    /// <param name="colors">0xRRGGBB, as the LEDs get them.</param>
    public Film(int width, int height, IReadOnlyList<int> colors, IReadOnlyList<FilmFrame> frames)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(width is >= 1 and <= MaxSide && height is >= 1 and <= MaxSide, true, nameof(width));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(colors.Count, MaxColors);
        ArgumentOutOfRangeException.ThrowIfNotEqual(frames.Count is >= 1 and <= MaxFrames, true, nameof(frames));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(SizeOf(width, height, colors.Count, frames.Count), MaxFileSize, nameof(frames));
        foreach (FilmFrame frame in frames)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Points.Length, width * height, nameof(frames));
            ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Milliseconds is >= MinMilliseconds and <= MaxMilliseconds, true, nameof(frames));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Points.Max(), colors.Count, nameof(frames));
        }
        (Width, Height, Colors, Frames) = (width, height, [.. colors], [.. frames]);
        _colors = [.. colors.Select(LightColor.FromHex)];
        _duration = Frames.Sum(f => f.Milliseconds);
        Id = BinaryPrimitives.ReadUInt32LittleEndian(ToFile().AsSpan(12));
    }

    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<int> Colors { get; }
    public IReadOnlyList<FilmFrame> Frames { get; }

    /// <summary>Tells two films apart: the checksum of the file.</summary>
    public uint Id { get; }

    /// <summary>An example, shown in a place where nothing is stored: a snowman, who lifts his hat.</summary>
    public static Film Sample { get; } = ReadSample();

    public static int SizeOf(int width, int height, int colors, int frames) => HeaderSize + 3 * colors + frames * (2 + width * height);

    /// <summary>Colour of a point; <paramref name="ground"/> for the ones that belong to it and all outside the picture.</summary>
    public LightColor Point(int frame, int column, int row, LightColor ground)
    {
        if (column < 0 || column >= Width || row < 0 || row >= Height) return ground;
        int number = Frames[frame].Points[row * Width + column];
        return number == 0 ? ground : _colors[number - 1];
    }

    /// <summary>Number of the picture that is shown at a moment when the film runs again and again.</summary>
    public int FrameAt(TimeSpan now)
    {
        double passed = now.TotalMilliseconds % _duration;
        int frame = 0;
        while (frame + 1 < Frames.Count && passed >= Frames[frame].Milliseconds) passed -= Frames[frame++].Milliseconds;
        return frame;
    }

    /// <summary>What is shown at a moment of the effect clock: one picture turning into the next.</summary>
    /// <param name="soft">The last part of the time of a picture that is used for that, 0 to 1.</param>
    internal (int Now, int Next, float Share) At(float t, float soft)
    {
        if (Frames.Count < 2) return (0, 0, 0f);
        // A whole number of runs in one turn of the effect clock, so that nothing jumps when that starts again.
        const float wrap = (float)Effect.ClockWrap;
        float runs = Noise.FloorInt(wrap * 1000f / _duration + 0.5f);
        float passed = Noise.Wrap01(t * ((runs < 1f ? 1f : runs) / wrap)) * _duration;
        int now = 0;
        while (now + 1 < Frames.Count && passed >= Frames[now].Milliseconds) passed -= Frames[now++].Milliseconds;
        float rest = Frames[now].Milliseconds - passed, change = soft * Frames[now].Milliseconds;
        return (now, (now + 1) % Frames.Count, rest < change ? LightColor.Smoothstep(1f - rest / change) : 0f);
    }

    public byte[] ToFile()
    {
        var file = new byte[SizeOf(Width, Height, Colors.Count, Frames.Count)];
        "LFLM"u8.CopyTo(file);
        (file[4], file[5], file[6], file[7]) = (1, (byte)Width, (byte)Height, (byte)Colors.Count);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(8), (ushort)Frames.Count);
        int at = HeaderSize;
        foreach (int color in Colors)
        {
            (file[at], file[at + 1], file[at + 2]) = ((byte)(color >> 16), (byte)(color >> 8), (byte)color);
            at += 3;
        }
        foreach (FilmFrame frame in Frames)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at), (ushort)frame.Milliseconds);
            at += 2;
        }
        foreach (FilmFrame frame in Frames)
        {
            frame.Points.CopyTo(file, at);
            at += frame.Points.Length;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), Checksum(file));
        return file;
    }

    /// <exception cref="InvalidDataException">The file is damaged or not a film.</exception>
    public static Film FromFile(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderSize || !file[..4].SequenceEqual("LFLM"u8)) throw new InvalidDataException("Not a Luminance picture.");
        if (file[4] != 1) throw new InvalidDataException("The picture comes from a newer program.");
        int width = file[5], height = file[6], colors = file[7], frames = BinaryPrimitives.ReadUInt16LittleEndian(file[8..]);
        if (file.Length != SizeOf(width, height, colors, frames)) throw new InvalidDataException("The picture does not have the length it claims.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(file[12..]) != Checksum(file)) throw new InvalidDataException("The picture is damaged.");

        int times = HeaderSize + 3 * colors, points = times + 2 * frames;
        var palette = new int[colors];
        for (int i = 0; i < colors; ++i) palette[i] = file[HeaderSize + 3 * i] << 16 | file[HeaderSize + 3 * i + 1] << 8 | file[HeaderSize + 3 * i + 2];
        var pictures = new FilmFrame[frames];
        for (int i = 0; i < frames; ++i)
        {
            pictures[i] = new FilmFrame(BinaryPrimitives.ReadUInt16LittleEndian(file[(times + 2 * i)..]),
                file.Slice(points + i * width * height, width * height).ToArray());
        }
        try
        {
            return new Film(width, height, palette, pictures);
        }
        catch (ArgumentException e)
        {
            throw new InvalidDataException("The picture is impossible.", e);
        }
    }

    private static uint Checksum(ReadOnlySpan<byte> file) => Crc32.Of(file[..12], file[HeaderSize..]);

    private static Film ReadSample()
    {
        using Stream from = typeof(Film).Assembly.GetManifestResourceStream("sample.film")!;
        var file = new byte[from.Length];
        from.ReadExactly(file);
        return FromFile(file);
    }
}
