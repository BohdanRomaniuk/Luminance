using Luminance.ViewModels;
using Luminance.ViewModels.Effects;
using Luminance.ViewModels.Trees;

namespace Luminance.App.Pages;

/// <summary>One tree: a live preview, on and off, brightness, and all effects.</summary>
public partial class TreePage : WatchingPage
{
    private readonly TreeViewModel _model;

    public TreePage(TreeViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
        WifiButton.IsVisible = model.Tree.IsAlone;
        OfflineAdvice.Text = model.Tree.IsAlone
            ? Text.Of("It is used without home Wi-Fi. Connect the phone to its own network, whose name begins with “Luminance-”, and come back.")
            : Text.Of("Is it plugged in, and is this phone in the same Wi-Fi? After the controller has been switched on, it takes half a minute until it answers.");
    }

    protected override async Task WatchAsync(CancellationToken cancel)
    {
        Preview.IsAnimated = true;
        try
        {
            await _model.WatchAsync(cancel);
        }
        finally
        {
            Preview.IsAnimated = false;
        }
    }

    protected override void OnClosed() => _model.Dispose();

    private void OnEffectTapped(object? sender, TappedEventArgs e) => _model.ShowCommand.Execute((EffectItem)((BindableObject)sender!).BindingContext);

    private async void OnAdjustClicked(object? sender, EventArgs e)
    {
        if (_model.Current is { } effect) await Navigation.PushAsync(new EffectPage(new EffectViewModel(_model, effect)));
    }

    private async void OnMapClicked(object? sender, EventArgs e) => await Navigation.PushAsync(new MapPage(_model));
    private async void OnScanClicked(object? sender, EventArgs e) => await Navigation.PushAsync(new ScanPage(_model));
    private async void OnSettingsClicked(object? sender, EventArgs e) => await Navigation.PushAsync(new SettingsPage(_model));
    private void OnWifiClicked(object? sender, EventArgs e) => PhoneServices.OpenWifiSettings();
}
