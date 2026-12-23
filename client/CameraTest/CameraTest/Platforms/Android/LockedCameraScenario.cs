using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using AndroidX.Camera.Camera2.InterOp;
using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using CameraTest.Measurement;
using CommunityToolkit.Maui.Core;
using Size = Android.Util.Size;

namespace CameraTest;

/// <summary>
/// Adds a stream of 1080p pictures with fixed exposure, sensitivity, white balance and focus to the toolkit's camera view.
/// The toolkit has no settings for any of these, so they are passed to the camera below it.
/// </summary>
sealed class LockedCameraScenario(LockSettings settings, Recorder recorder) : PlatformCameraScenario
{
    const long FrameNs = 1_000_000_000 / 30;

    ImageAnalysis? analysis;

    protected override UseCase CreateUseCase(PlatformCameraSession session)
    {
        var resolution = new ResolutionSelector.Builder()
            .SetAspectRatioStrategy(AspectRatioStrategy.Ratio169FallbackAutoStrategy!)!
            .SetResolutionStrategy(new ResolutionStrategy(
                new Size(Verdict.NeededWidth, Verdict.NeededHeight),
                ResolutionStrategy.FallbackRuleClosestLowerThenHigher))!
            .Build();

        var builder = new ImageAnalysis.Builder()
            .SetResolutionSelector(resolution!)!
            .SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest)!;

        // These settings win over the ones that CameraX chooses, and they apply to the preview as well.
        var camera = new Camera2Interop.Extender(builder);
        Lock(camera);
        camera.SetSessionCaptureCallback(new ResultReader(recorder));

        analysis = builder.Build()!;
        analysis.SetAnalyzer(session.AnalysisExecutor, new PictureReader(recorder));
        return analysis;
    }

    protected override void OnDetached()
    {
        analysis?.ClearAnalyzer();
        analysis?.Dispose();
        analysis = null;
    }

    void Lock(Camera2Interop.Extender camera)
    {
        Set(camera, CaptureRequest.ControlAeMode, (int)ControlAEMode.Off);
        Set(camera, CaptureRequest.SensorExposureTime, settings.ExposureNs);
        Set(camera, CaptureRequest.SensorSensitivity, settings.Iso);
        Set(camera, CaptureRequest.SensorFrameDuration, Math.Max(FrameNs, settings.ExposureNs));

        if (settings.Daylight)
        {
            Set(camera, CaptureRequest.ControlAwbMode, (int)ControlAwbMode.Daylight);
        }
        else
        {
            Set(camera, CaptureRequest.ControlAwbLock, Java.Lang.Boolean.True);
        }

        if (settings.Focus is float focus)
        {
            Set(camera, CaptureRequest.ControlAfMode, (int)ControlAFMode.Off);
            Set(camera, CaptureRequest.LensFocusDistance, focus);
        }
    }

    static void Set(Camera2Interop.Extender camera, CaptureRequest.Key? key, Java.Lang.Object? value) =>
        camera.SetCaptureRequestOption(key!, value!);

    /// <summary>Measures how bright each picture is. It looks at every 16th pixel of every 16th row, which is enough for a mean.</summary>
    sealed class PictureReader(Recorder recorder) : Java.Lang.Object, ImageAnalysis.IAnalyzer
    {
        const int Step = 16;

        public Size? DefaultTargetResolution => null;

        public void Analyze(IImageProxy? image)
        {
            if (image is null)
            {
                return;
            }

            try
            {
                var (brightness, white) = Measure(image);
                recorder.AddPicture(image.Width, image.Height, brightness, white);
            }
            finally
            {
                // The camera sends the next picture only after this one is closed.
                image.Close();
            }
        }

        static unsafe (double Brightness, double White) Measure(IImageProxy image)
        {
            var plane = image.GetPlanes()![0];
            var buffer = plane.Buffer!;
            var pixels = new ReadOnlySpan<byte>((void*)buffer.GetDirectBufferAddress(), buffer.Remaining());
            int width = image.Width, height = image.Height, rowStride = plane.RowStride;
            long sum = 0, white = 0;
            int count = 0;
            for (int y = 0; y < height; y += Step)
            {
                var row = pixels.Slice(y * rowStride, width);
                for (int x = 0; x < width; x += Step)
                {
                    byte value = row[x];
                    sum += value;
                    white += value >= Picture.NearlyWhite ? value : 0;
                    count++;
                }
            }

            return ((double)sum / count, (double)white / count);
        }
    }

    /// <summary>Reads back what the camera really used for each picture.</summary>
    sealed class ResultReader(Recorder recorder) : CameraCaptureSession.CaptureCallback
    {
        public override void OnCaptureCompleted(CameraCaptureSession session, CaptureRequest request, TotalCaptureResult result)
        {
            // A phone may leave out any of these values.
            var focusMode = Number(CaptureResult.ControlAfMode)?.IntValue();
            var whiteBalanceMode = Number(CaptureResult.ControlAwbMode)?.IntValue();
            var whiteBalanceHeld = (result.Get(CaptureResult.ControlAwbLock!) as Java.Lang.Boolean)?.BooleanValue();
            var gains = result.Get(CaptureResult.ColorCorrectionGains!) as RggbChannelVector;

            recorder.AddReading(new Reading
            {
                ExposureNs = Number(CaptureResult.SensorExposureTime)?.LongValue(),
                Iso = Number(CaptureResult.SensorSensitivity)?.IntValue(),
                AutoFocus = focusMode is null ? null : focusMode != (int)ControlAFMode.Off,
                Focus = Number(CaptureResult.LensFocusDistance)?.FloatValue(),
                AutoWhiteBalance = whiteBalanceMode switch
                {
                    null => null,
                    (int)ControlAwbMode.Auto => !whiteBalanceHeld,
                    _ => false,
                },
                RedGain = gains?.Red,
                BlueGain = gains?.Blue,
                Lens = OperatingSystem.IsAndroidVersionAtLeast(29) ? result.Get(CaptureResult.LogicalMultiCameraActivePhysicalId!)?.ToString() : null,
            });

            Java.Lang.Number? Number(CaptureResult.Key? key) => result.Get(key!) as Java.Lang.Number;
        }
    }
}
