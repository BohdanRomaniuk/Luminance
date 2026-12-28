using System.Numerics;

namespace Luminance.Core.Mapping;

/// <summary>
/// What the phone knows about a view besides the pictures: its lens and how it was held.
/// </summary>
/// <param name="Focal">
/// Focal length in pixels of the pictures. Android and iOS state it for every camera.
/// </param>
public sealed record Viewpoint(float Focal)
{
    /// <summary>Column of the middle of the lens; null if that is the middle of the pictures.</summary>
    public float? CentreX { get; init; }

    /// <summary>Row of the middle of the lens.</summary>
    public float? CentreY { get; init; }

    /// <summary>
    /// The direction "up" as the phone feels it, in the directions of the picture: x to the right, y
    /// down, z away from the viewer. A phone held upright has (0, -1, 0), one that looks up a little
    /// has a positive z. Null if it has no such sense.
    /// </summary>
    public Vector3? Up { get; init; }

    /// <summary>
    /// How far round the tree the phone stood by its own sensors, in turns; positive to the right. Only the difference
    /// between two views means something. A help for the start of the calculation; null if unknown.
    /// </summary>
    public float? Turn { get; init; }

    /// <summary>How far the phone looked upwards, in radians.</summary>
    internal double Pitch => Up is { } up ? Math.Asin(Math.Clamp(up.Z / up.Length(), -1f, 1f)) : 0;

    /// <summary>How far the phone was turned clockwise in the plane of the picture, in radians.</summary>
    internal double Roll => Up is { } up ? Math.Atan2(-up.X, -up.Y) : 0;
}
