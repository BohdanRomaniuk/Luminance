using Luminance.Core.Mapping;

namespace Luminance.Core.Preview;

/// <summary>
/// Shows the tree of a map in a picture, from any side: where every LED is drawn, and which one a finger has
/// touched.
/// </summary>
public sealed class TreeProjection
{
    private const float Distance = 3f;       // of the eye from the trunk, in heights of the tree
    private const float Filled = 0.88f;      // share of the picture the tree may take; the rest is for the glow

    private float _sin, _cos = 1f, _tiltSin, _tiltCos = 1f, _middleX, _middleY;

    /// <summary>A place in the picture.</summary>
    /// <param name="Near">Size compared to the trunk: more than 1 in front of it, less behind it.</param>
    public readonly record struct Spot(float X, float Y, float Near);

    /// <summary>The side that looks at the viewer in turns: 0 the front, 0.25 the right side.</summary>
    public float Turn { get; private set; }

    /// <summary>How far the viewer looks down on the tree, in turns.</summary>
    public float Tilt { get; private set; }

    public float Width { get; private set; } = 1f;
    public float Height { get; private set; } = 1f;

    /// <summary>Points of the picture for the height of the tree, measured at the trunk.</summary>
    public float Scale { get; private set; } = 1f;

    /// <summary>Size of a typical LED spot in the picture.</summary>
    public float Dot { get; private set; } = 1f;

    /// <summary>Chooses the size of the picture and the side.</summary>
    /// <param name="zoom">1 shows the whole tree.</param>
    /// <param name="shiftX">Moves the tree to the right, in points of the picture.</param>
    /// <param name="shiftY">Moves the tree down.</param>
    public void Set(LedMap map, float width, float height, float turn, float tilt = 0f, float zoom = 1f, float shiftX = 0f, float shiftY = 0f)
    {
        (Width, Height) = (Math.Max(width, 1f), Math.Max(height, 1f));
        Turn = turn - MathF.Floor(turn);
        Tilt = Math.Clamp(tilt, -0.12f, 0.2f);
        (_sin, _cos) = MathF.SinCos(MathF.Tau * Turn);
        (_tiltSin, _tiltCos) = MathF.SinCos(MathF.Tau * Tilt);
        // The lowest branches in front are nearer to the eye than the trunk: they look wider and reach further down.
        float radius = Math.Max(map.BaseRadius, 0.1f), nearest = Distance / (Distance - radius);
        (Scale, _middleX, _middleY) = (1f, 0f, 0f);
        float above = -Project(0f, 1f, 0f).Y;
        float below = Math.Max(Project(radius * _sin, 0f, radius * _cos).Y, Project(-radius * _sin, 0f, -radius * _cos).Y);
        Scale = zoom * Filled * MathF.Min(Height / (above + below), Width / (2f * radius * nearest));
        Dot = Math.Clamp(0.3f * map.Spacing, 0.008f, 0.022f) * Scale;
        (_middleX, _middleY) = (0.5f * Width + shiftX, 0.5f * (Height + (above - below) * Scale) + shiftY);
    }

    public Spot Project(in LedPosition led) => Project(led.X, led.Y, led.Z);

    private Spot Project(float x, float y, float z)
    {
        // Turned about the trunk, then tilted about the middle of the tree.
        float right = x * _cos - z * _sin, towards = x * _sin + z * _cos, up = y - 0.5f;
        float raised = up * _tiltCos - towards * _tiltSin;
        towards = up * _tiltSin + towards * _tiltCos;
        float near = Distance / (Distance - towards);
        return new Spot(_middleX + Scale * near * right, _middleY - Scale * near * raised, near);
    }

    /// <summary>What is seen at a place of the picture as far away as the trunk: how far to the right of it, and how high.</summary>
    public (float Across, float Up) Unproject(float x, float y) => ((x - _middleX) / Scale, (_middleY - y) / Scale / _tiltCos + 0.5f);

    /// <summary>The LED at a place of the picture, or null if there is none within reach. Of two close to each other the front one.</summary>
    public int? Find(LedMap map, float x, float y, float reach)
    {
        int? best = null;
        float least = float.MaxValue;
        foreach (LedPosition led in map.Leds)
        {
            Spot spot = Project(led);
            float away = MathF.Sqrt((spot.X - x) * (spot.X - x) + (spot.Y - y) * (spot.Y - y));
            if (away > reach) continue;
            float cost = away / reach + 2f * (1f - spot.Near);
            if (cost >= least) continue;
            least = cost;
            best = led.Index;
        }
        return best;
    }

    /// <summary>
    /// Moves an LED to another place of the picture. How far it is from the viewer stays the same: that can be
    /// changed from another side.
    /// </summary>
    public LedPosition Move(in LedPosition led, float x, float y)
    {
        float near = Project(led).Near, towards = Distance - Distance / near;
        float right = (x - _middleX) / (Scale * near), raised = (_middleY - y) / (Scale * near);
        float up = raised * _tiltCos + towards * _tiltSin;
        towards = towards * _tiltCos - raised * _tiltSin;
        LedFlags flags = led.Flags & LedFlags.Off | LedFlags.ByHand;
        return new LedPosition(led.Index, right * _cos + towards * _sin, up + 0.5f, towards * _cos - right * _sin, flags);
    }
}
