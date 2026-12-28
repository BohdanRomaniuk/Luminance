using Android.Content;
using Android.Hardware.Camera2;
using Android.Util;
using AndroidX.Camera.Camera2.InterOp;
using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using AndroidX.Camera.Extensions;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Device.Scanning;
using CameraFrame = Luminance.Device.Scanning.CameraFrame;
using CameraInfo = CommunityToolkit.Maui.Core.CameraInfo;
using Rect = Android.Graphics.Rect;
using Size = Android.Util.Size;
using SizeF = Android.Util.SizeF;

namespace Luminance.App;

/// <summary>
/// Adds a stream of 1080p pictures to the camera view of the toolkit. The toolkit has no settings for exposure,
/// sensitivity, white balance and focus, so they are passed to the camera below it.
/// </summary>
internal sealed class LockedCamera(Context context) : PlatformCameraScenario, ILockedCamera
{
    private const int LongSide = 1920, ShortSide = 1080;
    private const long FrameNs = 1_000_000_000 / 30;

    // Longer than some dimming cycles of an LED, so that every photo shows it at its true brightness.
    private const long WantedExposureNs = 10_000_000;

    // For a tree 2.5 m away, in 1/m.
    private const float WantedFocus = 0.4f;

    private readonly PhonePosture _posture = new(context);
    private readonly Lock _lock = new();
    private CameraCharacteristics? _facts;
    private ImageAnalysis? _analysis;
    private Request? _request;
    private volatile float _focal = 0.75f * LongSide;

    /// <summary>Somebody waits for a frame that was taken at this time or later.</summary>
    private sealed record Request(TimeSpan From, Photo? Reuse)
    {
        public TaskCompletionSource<CameraFrame> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public Viewpoint Viewpoint => new(_focal) { Up = _posture.Up, Turn = _posture.Turn };

    public async Task StartAsync(CameraView view, CancellationToken cancel)
    {
        IReadOnlyList<CameraInfo> cameras = await view.GetAvailableCameras(cancel);
        CameraInfo rear = cameras.FirstOrDefault(c => c.Position == CameraPosition.Rear) ?? throw new InvalidOperationException("The phone has no camera on its back.");
        _facts = ((CameraManager)context.GetSystemService(Context.CameraService)!).GetCameraCharacteristics(rear.DeviceId);

        view.StopCameraPreview();
        view.SelectedCamera = rear;
        view.Scenario = this;
        // Without this the toolkit switches on the phone's own automatic mode (night, HDR), which may ignore the fixed values.
        await view.SetExtensionMode(ExtensionMode.None, cancel);
        await view.StartCameraPreview(cancel);
    }

    public Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel)
    {
        var request = new Request(from, reuse);
        lock (_lock)
        {
            _request?.Done.TrySetCanceled();
            _request = request;
        }
        return request.Done.Task.WaitAsync(cancel);
    }

    protected override UseCase CreateUseCase(PlatformCameraSession session)
    {
        ResolutionSelector resolution = new ResolutionSelector.Builder()
            .SetAspectRatioStrategy(AspectRatioStrategy.Ratio169FallbackAutoStrategy!)!
            .SetResolutionStrategy(new ResolutionStrategy(new Size(LongSide, ShortSide), ResolutionStrategy.FallbackRuleClosestLowerThenHigher))!
            .Build()!;
        ImageAnalysis.Builder builder = new ImageAnalysis.Builder()
            .SetResolutionSelector(resolution)!
            .SetOutputImageFormat(ImageAnalysis.OutputImageFormatRgba8888)!
            .SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest)!;
        // These settings win over the ones CameraX chooses, and they apply to the picture on the screen as well.
        Fix(new Camera2Interop.Extender(builder));

        _analysis = builder.Build()!;
        _analysis.SetAnalyzer(session.AnalysisExecutor, new Reader(this));
        return _analysis;
    }

    protected override void OnDetached()
    {
        _analysis?.ClearAnalyzer();
        _analysis?.Dispose();
        _analysis = null;
    }

    private Java.Lang.Object? Fact(CameraCharacteristics.Key? key) => _facts?.Get(key!);
    private float? Number(CameraCharacteristics.Key? key) => (Fact(key) as Java.Lang.Number)?.FloatValue();
    private bool Offers(CameraCharacteristics.Key? key, int mode) => (int[]?)Fact(key) is { } modes && modes.Contains(mode);

    private void Fix(Camera2Interop.Extender camera)
    {
        if (Offers(CameraCharacteristics.RequestAvailableCapabilities, (int)RequestAvailableCapabilities.ManualSensor))
        {
            var exposure = Fact(CameraCharacteristics.SensorInfoExposureTimeRange) as Android.Util.Range;
            var sensitivity = Fact(CameraCharacteristics.SensorInfoSensitivityRange) as Android.Util.Range;
            long ns = exposure is null ? WantedExposureNs : Math.Clamp(WantedExposureNs, (long)(Java.Lang.Long)exposure.Lower!, (long)(Java.Lang.Long)exposure.Upper!);
            Set(CaptureRequest.ControlAeMode, (int)ControlAEMode.Off);
            Set(CaptureRequest.SensorExposureTime, ns);
            Set(CaptureRequest.SensorSensitivity, sensitivity is null ? 100 : (int)(Java.Lang.Integer)sensitivity.Lower!);
            Set(CaptureRequest.SensorFrameDuration, Math.Max(FrameNs, ns));
        }
        else
        {
            // Not every phone allows that. Then its own choice is at least held, and the LEDs are adapted to it.
            Set(CaptureRequest.ControlAeLock, Java.Lang.Boolean.True);
        }

        if (Offers(CameraCharacteristics.ControlAwbAvailableModes, (int)ControlAwbMode.Daylight)) Set(CaptureRequest.ControlAwbMode, (int)ControlAwbMode.Daylight);
        else Set(CaptureRequest.ControlAwbLock, Java.Lang.Boolean.True);

        if (Number(CameraCharacteristics.LensInfoMinimumFocusDistance) is > 0f and var nearest && Offers(CameraCharacteristics.ControlAfAvailableModes, (int)ControlAFMode.Off))
        {
            Set(CaptureRequest.ControlAfMode, (int)ControlAFMode.Off);
            Set(CaptureRequest.LensFocusDistance, Math.Min(WantedFocus, nearest));
        }
        // It would cut and shift the pictures.
        Set(CaptureRequest.ControlVideoStabilizationMode, (int)ControlVideoStabilizationMode.Off);

        void Set(CaptureRequest.Key? key, Java.Lang.Object? value) => camera.SetCaptureRequestOption(key!, value!);
    }

    /// <summary>Focal length in points of a picture of this size.</summary>
    private float FocalFor(int width, int height)
    {
        if ((float[]?)Fact(CameraCharacteristics.LensInfoAvailableFocalLengths) is not [> 0f and var focal, ..]) return _focal;
        if (Fact(CameraCharacteristics.SensorInfoPhysicalSize) is not SizeF { Width: > 0f } sensor) return _focal;
        if (Fact(CameraCharacteristics.SensorInfoPixelArraySize) is not Size { Width: > 0 } pixels) return _focal;
        if (Fact(CameraCharacteristics.SensorInfoActiveArraySize) is not Rect used) return _focal;
        // The picture is the largest part of the sensor that has its shape.
        float part = Math.Min(used.Width(), used.Height() * width / (float)height);
        return focal / sensor.Width * pixels.Width * width / part;
    }

    /// <summary>Gives a frame to whoever waits for it; the others are thrown away unread.</summary>
    private unsafe void Take(IImageProxy image)
    {
        TimeSpan taken = TimeSpan.FromTicks(image.ImageInfo!.Timestamp / 100);
        Request? request;
        lock (_lock)
        {
            if (_request is null || taken < _request.From) return;
            request = _request;
            _request = null;
        }
        try
        {
            var plane = image.GetPlanes()![0];
            Java.Nio.ByteBuffer buffer = plane.Buffer!;
            var pixels = new ReadOnlySpan<byte>((void*)buffer.GetDirectBufferAddress(), buffer.Capacity());
            _focal = FocalFor(image.Width, image.Height);
            Photo photo = Photo.FromRgba(pixels, image.Width, image.Height, plane.RowStride, image.ImageInfo.RotationDegrees, request.Reuse);
            request.Done.TrySetResult(new CameraFrame(photo, taken));
        }
        catch (Exception e)
        {
            request.Done.TrySetException(e);
        }
    }

    public void Dispose() => _posture.Dispose();

    private sealed class Reader(LockedCamera camera) : Java.Lang.Object, ImageAnalysis.IAnalyzer
    {
        public Size? DefaultTargetResolution => null;

        public void Analyze(IImageProxy? image)
        {
            if (image is null) return;
            try
            {
                camera.Take(image);
            }
            finally
            {
                image.Close();    // only then the camera sends the next one
            }
        }
    }
}
