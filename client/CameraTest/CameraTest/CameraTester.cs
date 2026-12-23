using AndroidX.Camera.Extensions;
using CameraTest.Measurement;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CameraTest;

/// <param name="Fraction">How much of the current step is done, from 0 to 1.</param>
/// <param name="Live">What the camera does right now.</param>
sealed record TestProgress(string Step, double Fraction, string Live);

/// <summary>Runs the test on the camera view of the page: a short run with less exposure, then the full minute.</summary>
sealed class CameraTester(CameraView view)
{
    static readonly TimeSpan ShortRun = TimeSpan.FromSeconds(5);
    static readonly TimeSpan FullRun = TimeSpan.FromMinutes(1);
    static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(15);
    static readonly TimeSpan SettlingTime = TimeSpan.FromSeconds(1.5);

    readonly List<string> errors = [];

    public async Task<Verdict> RunAsync(Report report, IProgress<TestProgress> progress, CancellationToken token)
    {
        view.ErrorOccurred += OnError;
        try
        {
            var cameras = await view.GetAvailableCameras(token);
            var camera = cameras.FirstOrDefault(c => c.Position == CameraPosition.Rear)
                ?? throw new InvalidOperationException("The phone reports no rear camera.");
            view.SelectedCamera = camera;

            var facts = CameraFactsReader.Read(camera.DeviceId);
            var asked = LockSettings.For(facts);
            report.Add(facts);
            report.Add(asked);

            var shorter = asked.Darker(facts);
            var darker = await MeasureAsync("Trying a shorter exposure", shorter, ShortRun, progress, token);
            report.Add(shorter, darker);

            var main = await MeasureAsync("Watching the locked camera for one minute", asked, FullRun, progress, token);
            report.Add(asked, main);

            var verdict = Verdict.Judge(facts, asked, darker, main);
            report.Add(verdict);
            return verdict;
        }
        finally
        {
            view.ErrorOccurred -= OnError;
            errors.ForEach(report.Add);

            // Show the plain picture again, so that the user can aim for the next run. The command reports errors instead of throwing them.
            view.StopCameraPreview();
            view.Scenario = null;
            view.StartCameraPreviewCommand.Execute(CancellationToken.None);
        }
    }

    async Task<CameraRun> MeasureAsync(string step, LockSettings settings, TimeSpan duration, IProgress<TestProgress> progress, CancellationToken token)
    {
        progress.Report(new TestProgress(step, 0, "Starting the camera"));
        var recorder = new Recorder();
        view.StopCameraPreview();
        view.Scenario = new LockedCameraScenario(settings, recorder);

        // Without this call the toolkit switches on the phone's own automatic mode (night, HDR), which may ignore the locked values.
        await view.SetExtensionMode(ExtensionMode.None, token);
        await view.StartCameraPreview(token);

        while (recorder.Snapshot() is { Pictures.Count: 0 } waiting)
        {
            if (waiting.Duration > StartLimit)
            {
                throw new TimeoutException($"No picture arrived within {StartLimit.TotalSeconds:0} seconds. The camera took {waiting.Readings.Count}.");
            }

            await Task.Delay(100, token);
        }

        await Task.Delay(SettlingTime, token);
        recorder.Restart();
        CameraRun run;
        do
        {
            await Task.Delay(250, token);
            run = recorder.Snapshot();
            progress.Report(new TestProgress(step, run.Duration / duration, Live(run)));
        }
        while (run.Duration < duration);

        return run;
    }

    static string Live(CameraRun run)
    {
        var last = run.Readings.LastOrDefault();
        return $"{run.Rate:0} pictures per second, {(last.ExposureNs is { } ns ? Text.Exposure(ns) : "exposure unknown")}, ISO {last.Iso?.ToString() ?? "unknown"}";
    }

    void OnError(object? sender, ErrorOccurredEventArgs e) => errors.Add($"Camera error: {e.Exception.GetBaseException().Message}");
}
