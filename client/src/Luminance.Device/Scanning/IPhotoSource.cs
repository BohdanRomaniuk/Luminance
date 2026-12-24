using Luminance.Core.Imaging;
using Luminance.Core.Mapping;

namespace Luminance.Device.Scanning;

/// <summary>A camera that delivers one frame after another, with everything about it held constant.</summary>
public interface IPhotoSource
{
    /// <summary>The lens, and how the phone is held at the moment.</summary>
    Viewpoint Viewpoint { get; }

    /// <summary>The next frame the camera delivers after this call, upright.</summary>
    /// <param name="reuse">A photo that is no longer needed and may be overwritten.</param>
    Task<Photo> NextAsync(Photo? reuse, CancellationToken cancel);
}
