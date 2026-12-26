using CommunityToolkit.Maui.Views;
using Luminance.Device.Scanning;

namespace Luminance.App;

/// <summary>The rear camera of the phone with exposure, sensitivity, white balance and focus held constant.</summary>
internal interface ILockedCamera : IPhotoSource, IDisposable
{
    /// <summary>Starts it; the view shows what it sees.</summary>
    /// <exception cref="InvalidOperationException">The phone has no such camera.</exception>
    Task StartAsync(CameraView view, CancellationToken cancel);
}
