using System.Buffers.Binary;

namespace Luminance.Core.Mapping;

/// <summary>What is known about the position of an LED. The numbers are those of the file.</summary>
[Flags]
public enum LedFlags : byte
{
    None = 0,

    /// <summary>Not seen by the camera, placed between its neighbours on the string.</summary>
    Interpolated = 1,

    /// <summary>Seen from one side only: height and side are right, the depth is assumed.</summary>
    DepthGuessed = 2,

    /// <summary>No usable position: pictures and text leave this LED dark.</summary>
    Unknown = 4,

    /// <summary>Broken or unwanted: always dark.</summary>
    Off = 8,

    /// <summary>Moved by hand on the map page.</summary>
    ByHand = 16,
}

/// <summary>
/// Where one LED hangs. The unit is the height of the tree from its lowest to its highest LED;
/// the trunk is at x = z = 0. x points to the right seen from the front, y up, z towards the viewer.
/// </summary>
public readonly record struct LedPosition
{
    public LedPosition(int index, float x, float y, float z, LedFlags flags = LedFlags.None, byte quality = 100)
    {
        Index = index;
        X = x;
        Y = y;
        Z = z;
        Flags = flags;
        Quality = quality;
        Height = Math.Clamp(y, 0f, 1f);
        Radius = MathF.Sqrt(x * x + z * z);
        float turn = Radius > 0f ? MathF.Atan2(x, z) / 6.28318530718f : 0f;
        if (turn < 0f) turn += 1f;
        Turn = turn < 1f ? turn : 0f;
    }

    /// <summary>Place on the string, from 0.</summary>
    public int Index { get; }
    public float X { get; }
    public float Y { get; }
    public float Z { get; }

    /// <summary>Y, held between 0 and 1.</summary>
    public float Height { get; }

    /// <summary>Place round the trunk in turns: 0 in front, 0.25 on the right, always below 1.</summary>
    public float Turn { get; }

    /// <summary>Distance from the trunk.</summary>
    public float Radius { get; }
    public LedFlags Flags { get; }

    /// <summary>How far the position can be trusted, 0 to 100.</summary>
    public byte Quality { get; }

    /// <summary>Whether the effects can rely on this place.</summary>
    public bool Known => (Flags & LedFlags.Unknown) == 0;
}

/// <summary>From how many sides a map was made.</summary>
public enum MapView : byte
{
    /// <summary>Not scanned: the LEDs are assumed to wind evenly round a cone.</summary>
    Guessed = 1,
    FrontOnly = 2,
    AllSides = 3,
}

/// <summary>
/// The place of every LED on the tree: what the scan produces, the controller stores and the
/// effects are drawn with. The file format is described in docs/protocol.md.
/// </summary>
public sealed class LedMap
{
    public const int MaxLeds = 600;
    private const int HeaderSize = 32, RecordSize = 8;
    private const float Unit = 16384f;

    private readonly LedPosition[] _leds;

    public LedMap(IReadOnlyList<LedPosition> leds, float baseRadius, float topRadius, float spacing, MapView view,
        uint id, int heightMm = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(leds.Count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(leds.Count, MaxLeds);
        _leds = [.. leds];
        BaseRadius = baseRadius;
        TopRadius = topRadius;
        Spacing = spacing;
        View = view;
        Id = id;
        HeightMm = heightMm;
    }

    public int Count => _leds.Length;
    public LedPosition this[int led] => _leds[led];
    public ReadOnlySpan<LedPosition> Leds => _leds;

    /// <summary>Radius of the cone the LEDs hang on, at the bottom ...</summary>
    public float BaseRadius { get; }

    /// <summary>... and at the top.</summary>
    public float TopRadius { get; }

    /// <summary>Typical distance from an LED to its nearest one: no detail can be finer.</summary>
    public float Spacing { get; }
    public MapView View { get; }

    /// <summary>Tells two maps apart; 0 for a guessed one.</summary>
    public uint Id { get; }

    /// <summary>Real height of the tree, 0 if nobody has measured it.</summary>
    public int HeightMm { get; }

    public float RadiusAt(float y) => BaseRadius + (TopRadius - BaseRadius) * Math.Clamp(y, 0f, 1f);

    /// <summary>The same map with some LEDs changed, under a new number.</summary>
    public LedMap With(IEnumerable<LedPosition> changed, uint id)
    {
        LedPosition[] leds = [.. _leds];
        foreach (LedPosition led in changed) leds[led.Index] = led;
        return new LedMap(leds, BaseRadius, TopRadius, Spacing, View, id, HeightMm);
    }

    /// <summary>
    /// Without a scan: the string is assumed to wind evenly round a cone from the bottom to
    /// the top. The controller does the same until it gets a map.
    /// </summary>
    public static LedMap Guess(int leds, int windings)
    {
        const float r0 = 0.3f, r1 = 0.02f, slope = r0 - r1;
        var places = new LedPosition[leds];
        for (int i = 0; i < leds; ++i)
        {
            // An even winding uses more string near the bottom, where the way round is longer.
            float share = leds > 1 ? i / (float)(leds - 1) : 0f;
            float root = r0 * r0 - slope * share * (r0 + r1);
            float h = Math.Clamp((r0 - MathF.Sqrt(MathF.Max(root, 0f))) / slope, 0f, 1f);
            float angle = 6.28318530718f * windings * h, radius = r0 + (r1 - r0) * h;
            places[i] = new LedPosition(i, radius * MathF.Sin(angle), h, radius * MathF.Cos(angle), LedFlags.Interpolated, 0);
        }
        float area = 0.5f * 6.28318530718f * (r0 + r1);
        return new LedMap(places, r0, r1, MathF.Sqrt(area / leds), MapView.Guessed, 0);
    }

    public byte[] ToFile()
    {
        var file = new byte[HeaderSize + Count * RecordSize];
        "LMAP"u8.CopyTo(file);
        file[4] = 1;
        file[5] = RecordSize;
        Put16(file, 6, Count);
        file[8] = (byte)View;
        Put16(file, 10, HeightMm);
        Put16(file, 12, Length(BaseRadius));
        Put16(file, 14, Length(TopRadius));
        Put16(file, 16, Length(Spacing));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(20), Id);
        for (int i = 0; i < Count; ++i)
        {
            Span<byte> record = file.AsSpan(HeaderSize + i * RecordSize, RecordSize);
            BinaryPrimitives.WriteInt16LittleEndian(record, Coordinate(_leds[i].X));
            BinaryPrimitives.WriteInt16LittleEndian(record[2..], Coordinate(_leds[i].Y));
            BinaryPrimitives.WriteInt16LittleEndian(record[4..], Coordinate(_leds[i].Z));
            record[6] = _leds[i].Quality;
            record[7] = (byte)_leds[i].Flags;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(28), Checksum(file));
        return file;
    }

    /// <summary>Reads a map file; throws <see cref="InvalidDataException"/> if it is damaged.</summary>
    public static LedMap FromFile(ReadOnlySpan<byte> file)
    {
        if (file.Length < HeaderSize || !file[..4].SequenceEqual("LMAP"u8)) throw new InvalidDataException("Not a Luminance map.");
        if (file[4] != 1 || file[5] != RecordSize) throw new InvalidDataException("The map comes from a newer program.");
        int leds = BinaryPrimitives.ReadUInt16LittleEndian(file[6..]);
        if (leds is 0 or > MaxLeds || file.Length != HeaderSize + leds * RecordSize)
            throw new InvalidDataException("The map does not have the length it claims.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(file[28..]) != Checksum(file)) throw new InvalidDataException("The map is damaged.");
        if (file[8] is < 1 or > 3 || Get(file, 12) <= 0f) throw new InvalidDataException("The map describes an impossible tree.");

        var places = new LedPosition[leds];
        for (int i = 0; i < leds; ++i)
        {
            ReadOnlySpan<byte> r = file.Slice(HeaderSize + i * RecordSize, RecordSize);
            places[i] = new LedPosition(i, BinaryPrimitives.ReadInt16LittleEndian(r) / Unit,
                BinaryPrimitives.ReadInt16LittleEndian(r[2..]) / Unit, BinaryPrimitives.ReadInt16LittleEndian(r[4..]) / Unit,
                (LedFlags)r[7], r[6]);
        }
        float spacing = Get(file, 16);
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(file[20..]);
        return new LedMap(places, Get(file, 12), Get(file, 14), spacing > 0f ? spacing : 0.05f, (MapView)file[8],
            id != 0 ? id : 1, BinaryPrimitives.ReadUInt16LittleEndian(file[10..]));
    }

    private static float Get(ReadOnlySpan<byte> file, int at) => BinaryPrimitives.ReadUInt16LittleEndian(file[at..]) / Unit;

    private static void Put16(byte[] file, int at, int value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at), (ushort)Math.Clamp(value, 0, ushort.MaxValue));

    private static int Length(float value) => (int)MathF.Round(value * Unit);

    private static short Coordinate(float value) => (short)Math.Clamp(MathF.Round(value * Unit), short.MinValue, short.MaxValue);

    private static uint Checksum(ReadOnlySpan<byte> file)
    {
        uint crc = uint.MaxValue;
        foreach (byte b in file[..28]) crc = Step(crc, b);
        foreach (byte b in file[HeaderSize..]) crc = Step(crc, b);
        return ~crc;

        static uint Step(uint crc, byte value)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; ++bit) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320 : crc >> 1;
            return crc;
        }
    }
}
