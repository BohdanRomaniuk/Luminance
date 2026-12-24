using Luminance.Core.Imaging;
using Luminance.Core.Mapping;

namespace Luminance.Device.Scanning;

/// <summary>A photo and the moment it was taken.</summary>
/// <param name="Taken">When the exposure began, by the clock of the camera: only differences mean something.</param>
public readonly record struct CameraFrame(Photo Photo, TimeSpan Taken);

/// <summary>A camera that delivers one frame after another, with everything about it held constant.</summary>
public interface IPhotoSource
{
    /// <summary>The lens, and how the phone is held at the moment.</summary>
    Viewpoint Viewpoint { get; }

    /// <summary>The next frame that was taken at a certain moment or later, upright. Earlier ones are left out.</summary>
    /// <param name="from">By the clock of the camera.</param>
    /// <param name="reuse">A photo that is no longer needed and may be overwritten.</param>
    Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel);
}
