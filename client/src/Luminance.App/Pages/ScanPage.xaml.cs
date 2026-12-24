using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Luminance.App.Controls;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Core.Simulation;
using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.Device.Scanning;
using Luminance.ViewModels;
using Luminance.ViewModels.Scans;
using Luminance.ViewModels.Trees;
using CameraFrame = Luminance.Device.Scanning.CameraFrame;

namespace Luminance.App.Pages;

/// <summary>Leads the user round the tree while the camera finds the LEDs.</summary>
public partial class ScanPage : WatchingPage
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(100);

    // Smaller than the photos of a phone, so that they are calculated fast enough.
    private static readonly CameraSettings DemoSettings = new() { Width = 432, Height = 768, Focal = 930 };

    private readonly TreeViewModel _tree;
    private readonly ScanViewModel _model;
    private ILockedCamera? _camera;
    private DemoCamera? _demo;
    private PhotoView? _demoPicture;

    public ScanPage(TreeViewModel tree)
    {
        InitializeComponent();
        _tree = tree;
        BindingContext = _model = new ScanViewModel(tree, tree.Tree.IsDemo ? null : LastScan.Begin);
        _model.Finished += OnFinished;
    }

    protected override async Task WatchAsync(CancellationToken cancel)
    {
        DeviceDisplay.Current.KeepScreenOn = true;
        using IDisposable? wifi = await _tree.HoldWifiAsync(cancel);
        try
        {
            while (true)
            {
                if (_demo is { } demo && !_model.IsWorking && !_model.IsBusy) await WalkAsync(demo, cancel);
                _model.Follow();
                await Task.Delay(Step, cancel);
            }
        }
        finally
        {
            DeviceDisplay.Current.KeepScreenOn = false;
        }
    }

    protected override async void OnClosed()
    {
        _camera?.Dispose();
        await _model.DisposeAsync();
    }

    private async void OnStartClicked(object? sender, EventArgs e)
    {
        StartButton.IsEnabled = false;
        _model.Problem = null;
        IPhotoSource? camera = _tree.Controller is DemoController controller ? StartDemo(controller) : await StartCameraAsync();
        if (camera is not null) await _model.BeginAsync(camera);
        StartButton.IsEnabled = true;
    }

    private async Task<IPhotoSource?> StartCameraAsync()
    {
        if (_camera is not null) return _camera;
        if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
        {
            _model.Problem = Text.Of("Without the camera there is no scan. Allow it for this application in the settings of the phone.");
            return null;
        }
        var view = new CameraView();
        view.ErrorOccurred += OnCameraError;
        Picture.Add(view);
        ILockedCamera camera = PhoneServices.CreateCamera();
        try
        {
            await camera.StartAsync(view, CancellationToken.None);
            return _camera = camera;
        }
        catch (Exception e) when (e is InvalidOperationException or CameraException)
        {
            camera.Dispose();
            Picture.Remove(view);
            _model.Problem = Text.Of("The camera does not start: {0}", e.Message);
            return null;
        }
    }

    private void OnCameraError(object? sender, ErrorOccurredEventArgs e) => _model.Problem = Text.Of("The camera does not start: {0}", e.Exception.GetBaseException().Message);

    // The page of the tree stays open: when it is closed, the connection that the map needs is closed as well.
    private async void OnFinished() => await Navigation.GoFromStartAsync(Navigation.NavigationStack.OfType<TreePage>().FirstOrDefault() ?? new TreePage(_tree), new MapPage(_tree));

    // ---- demonstration: the phone walks by itself ----

    private ShownCamera StartDemo(DemoController controller)
    {
        _demo ??= new DemoCamera(controller, DemoSettings);
        if (_demoPicture is null) Picture.Add(_demoPicture = new PhotoView());
        return new ShownCamera(_demo, _demoPicture);
    }

    private async Task WalkAsync(DemoCamera demo, CancellationToken cancel)
    {
        if (_model.Target is { } target)
        {
            float way = target - demo.Turn;
            way -= MathF.Round(way);
            demo.Turn = Math.Abs(way) < 0.03f ? target : demo.Turn + 0.03f * Math.Sign(way);
        }
        CameraFrame frame = await demo.NextAsync(TimeSpan.MinValue, null, cancel);
        _demoPicture!.Show(frame.Photo);
    }

    /// <summary>Shows on the page every photo the scan takes.</summary>
    private sealed class ShownCamera(DemoCamera camera, PhotoView view) : IPhotoSource
    {
        public Viewpoint Viewpoint => camera.Viewpoint;

        public async Task<CameraFrame> NextAsync(TimeSpan from, Photo? reuse, CancellationToken cancel)
        {
            CameraFrame frame = await camera.NextAsync(from, reuse, cancel);
            view.Dispatcher.Dispatch(() => view.Show(frame.Photo));
            return frame;
        }
    }
}
