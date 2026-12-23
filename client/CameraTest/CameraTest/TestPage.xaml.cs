using CameraTest.Measurement;

namespace CameraTest;

public partial class TestPage : ContentPage
{
    CancellationTokenSource? running;
    Report report = new();

    public TestPage()
    {
        InitializeComponent();
        Show("Luminance camera test",
            "This test finds out whether an app can fix the exposure, sensitivity, white balance and focus of this phone's camera.\n\n" +
            "1. Point the rear camera at a lit part of the room where nothing moves, such as a wall next to a lamp.\n" +
            "2. Keep the phone still, best on a table or against a wall.\n" +
            "3. Press Start and wait a little over a minute.");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // The camera view shows the picture by itself as soon as the camera is allowed.
        await Permissions.RequestAsync<Permissions.Camera>();
    }

    /// <summary>Android stops the camera when the app leaves the screen, so a test that runs at this time says nothing about the camera.</summary>
    public void OnLeftScreen() => running?.Cancel();

    async void OnStartClicked(object? sender, EventArgs e)
    {
        if (running is not null)
        {
            running.Cancel();
            return;
        }

        running = new CancellationTokenSource();
        try
        {
            if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
            {
                Show("The camera is not allowed", "Allow the camera for this app in the Android settings, then press Start again.");
                return;
            }

            report = new Report();
            report.Add($"Luminance camera test {AppInfo.Current.VersionString}");
            report.Add($"Phone: {DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}, Android {DeviceInfo.Current.VersionString}");
            Show("Testing", "Keep the phone still and this app on the screen.");
            StartButton.Text = "Stop";
            ProgressPanel.IsVisible = true;
            DeviceDisplay.Current.KeepScreenOn = true;

            var verdict = await new CameraTester(Camera).RunAsync(report, new Progress<TestProgress>(ShowProgress), running.Token);
            Show(verdict.Headline, verdict.Meaning, verdict.Checks);
        }
        catch (OperationCanceledException)
        {
            Show("The test was stopped", "It needs the whole time with this app on the screen. Press Start to run it again.");
        }
        catch (Exception ex)
        {
            report.Add($"Stopped by an error: {ex}");
            Show("The test could not finish", ex.Message, []);
        }
        finally
        {
            DeviceDisplay.Current.KeepScreenOn = false;
            ProgressPanel.IsVisible = false;
            StartButton.Text = "Start";
            running.Dispose();
            running = null;
        }
    }

    async void OnCopyClicked(object? sender, EventArgs e)
    {
        await Clipboard.Default.SetTextAsync(report.ToString());
        CopyButton.Text = "Copied";
    }

    async void OnShareClicked(object? sender, EventArgs e) =>
        await Share.Default.RequestAsync(report.ToString(), "Luminance camera test");

    void ShowProgress(TestProgress progress)
    {
        // The last progress can arrive after the end of the test.
        if (running is not null)
        {
            Headline.Text = progress.Step;
            Progress.Progress = progress.Fraction;
            Live.Text = progress.Live;
        }
    }

    /// <param name="checks">The single results. They are null when there is no report to send.</param>
    void Show(string headline, string explanation, IReadOnlyList<Check>? checks = null)
    {
        Headline.Text = headline;
        Explanation.Text = explanation;
        BindableLayout.SetItemsSource(Checks, checks);
        ReportButtons.IsVisible = checks is not null;
        CopyButton.Text = "Copy report";
    }
}
