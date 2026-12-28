using System.Numerics;
using Android.Content;
using Android.Hardware;
using Android.Runtime;

namespace Luminance.App;

/// <summary>How the phone is held: where "up" is, and how far it has been turned to the side.</summary>
/// <remarks>
/// Android calculates the posture from gravity and the rate of turning. The magnetic compass is left out on
/// purpose: steel in the house bends it.
/// </remarks>
internal sealed class PhonePosture : Java.Lang.Object, ISensorEventListener
{
    private readonly SensorManager _sensors;
    private readonly float[] _turned = new float[9];

    public PhonePosture(Context context)
    {
        _sensors = (SensorManager)context.GetSystemService(Context.SensorService)!;
        Sensor? sensor = _sensors.GetDefaultSensor(SensorType.GameRotationVector) ?? _sensors.GetDefaultSensor(SensorType.Gravity)
            ?? _sensors.GetDefaultSensor(SensorType.Accelerometer);
        if (sensor is not null) _sensors.RegisterListener(this, sensor, SensorDelay.Game);
    }

    /// <summary>In the directions of the picture: x right, y down, z away from the viewer. Null if unknown.</summary>
    public Vector3? Up { get; private set; }

    /// <summary>Way round the tree in turns, to the right, from any beginning. Null if the phone has no gyroscope.</summary>
    public float? Turn { get; private set; }

    public void OnSensorChanged(SensorEvent? e)
    {
        if (e?.Values is not { Count: >= 3 } values) return;
        Vector3 up;    // in the directions of the phone: x right, y to its upper end, z out of the screen
        if (e.Sensor?.Type == SensorType.GameRotationVector)
        {
            SensorManager.GetRotationMatrixFromVector(_turned, [.. values.Take(4)]);    // some phones refuse more
            up = new Vector3(_turned[6], _turned[7], _turned[8]);
            // The direction the camera looks in, on the ground. Somebody who walks to the right round the tree turns to the left.
            Turn = MathF.Atan2(_turned[2], -_turned[5]) / MathF.Tau;
        }
        else
        {
            up = new Vector3(values[0], values[1], values[2]);
        }
        if (up.Length() > 0.01f) Up = Vector3.Normalize(new Vector3(up.X, -up.Y, -up.Z));
    }

    public void OnAccuracyChanged(Sensor? sensor, [GeneratedEnum] SensorStatus accuracy)
    {
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _sensors.UnregisterListener(this);
        base.Dispose(disposing);
    }
}
