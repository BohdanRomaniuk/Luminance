namespace CameraTest.Measurement;

/// <summary>What the phone says its camera can do, read before anything is switched on.</summary>
public sealed record CameraFacts
{
    public required string CameraId { get; init; }

    public required string HardwareLevel { get; init; }

    /// <summary>The phone promises that an app may set exposure, sensitivity and focus itself.</summary>
    public required bool ManualSensor { get; init; }

    public (long Min, long Max)? ExposureNs { get; init; }

    public (int Min, int Max)? Iso { get; init; }

    /// <summary>The camera has a fixed white balance for daylight.</summary>
    public required bool DaylightPreset { get; init; }

    /// <summary>Nearest focus distance in dioptres (1 / metres). Zero means that the lens cannot move.</summary>
    public required float NearestFocus { get; init; }

    public required string FocusScale { get; init; }

    /// <summary>Highest rate of 1920 x 1080 pictures per second, or null when the camera does not offer this size.</summary>
    public double? MaxRate { get; init; }
}
