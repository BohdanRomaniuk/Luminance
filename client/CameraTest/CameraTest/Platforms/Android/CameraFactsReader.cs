using Android.Content;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using CameraTest.Measurement;
using Size = Android.Util.Size;

namespace CameraTest;

/// <summary>Asks Android itself, not the camera packages, so that a missing feature can be told apart from a fault in them.</summary>
static class CameraFactsReader
{
    public static CameraFacts Read(string cameraId)
    {
        var manager = (CameraManager)Platform.AppContext.GetSystemService(Context.CameraService)!;
        var camera = manager.GetCameraCharacteristics(cameraId);

        var capabilities = (int[]?)camera.Get(CameraCharacteristics.RequestAvailableCapabilities!) ?? [];
        var whiteBalance = (int[]?)camera.Get(CameraCharacteristics.ControlAwbAvailableModes!) ?? [];
        var level = (InfoSupportedHardwareLevel?)Number(CameraCharacteristics.InfoSupportedHardwareLevel)?.IntValue();
        var focusScale = (LensInfoFocusDistanceCalibration?)Number(CameraCharacteristics.LensInfoFocusDistanceCalibration)?.IntValue();
        var exposure = camera.Get(CameraCharacteristics.SensorInfoExposureTimeRange!) as Android.Util.Range;
        var iso = camera.Get(CameraCharacteristics.SensorInfoSensitivityRange!) as Android.Util.Range;

        return new CameraFacts
        {
            CameraId = cameraId,
            HardwareLevel = level switch
            {
                null => "not reported",
                InfoSupportedHardwareLevel.I3 => "3",
                _ => level.Value.ToString(),
            },
            ManualSensor = capabilities.Contains((int)RequestAvailableCapabilities.ManualSensor),
            ExposureNs = exposure is null ? null : ((long)(Java.Lang.Long)exposure.Lower!, (long)(Java.Lang.Long)exposure.Upper!),
            Iso = iso is null ? null : ((int)(Java.Lang.Integer)iso.Lower!, (int)(Java.Lang.Integer)iso.Upper!),
            DaylightPreset = whiteBalance.Contains((int)ControlAwbMode.Daylight),
            NearestFocus = Number(CameraCharacteristics.LensInfoMinimumFocusDistance)?.FloatValue() ?? 0,
            FocusScale = focusScale?.ToString() ?? "not reported",
            MaxRate = MaxRate((StreamConfigurationMap?)camera.Get(CameraCharacteristics.ScalerStreamConfigurationMap!)),
        };

        // A phone may leave out any of these values.
        Java.Lang.Number? Number(CameraCharacteristics.Key? key) => camera.Get(key!) as Java.Lang.Number;
    }

    static double? MaxRate(StreamConfigurationMap? streams)
    {
        const int format = (int)ImageFormatType.Yuv420888;
        var size = new Size(Verdict.NeededWidth, Verdict.NeededHeight);
        if (streams?.GetOutputSizes(format)?.Contains(size) != true)
        {
            return null;
        }

        // Zero means that the camera does not tell. Every camera that offers this size reaches its normal rate then.
        long shortestNs = streams.GetOutputMinFrameDuration(format, size);
        return shortestNs > 0 ? 1e9 / shortestNs : 30;
    }
}
