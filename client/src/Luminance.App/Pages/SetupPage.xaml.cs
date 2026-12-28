using Luminance.Device;
using Luminance.ViewModels;
using Luminance.ViewModels.Trees;

namespace Luminance.App.Pages;

/// <summary>Brings a controller into the home Wi-Fi.</summary>
public partial class SetupPage : WatchingPage
{
    private readonly SetupViewModel _model;
    private readonly bool _isNew;

    /// <param name="isNew">Whether the tree is set up for the first time, so that the LED string comes next.</param>
    public SetupPage(SetupViewModel model, bool isNew = true)
    {
        InitializeComponent();
        BindingContext = _model = model;
        _isNew = isNew;
        AlonePanel.IsVisible = isNew;
        model.Finished += OnFinished;
    }

    protected override async Task WatchAsync(CancellationToken cancel)
    {
        if (_model.Networks.Count == 0 && !_model.IsSearching) await _model.SearchCommand.ExecuteAsync(null);
    }

    protected override void OnClosed() => _model.Dispose();

    private async void OnFinished(KnownTree tree)
    {
        var model = new TreeViewModel(tree, App.Trees);
        await Navigation.GoFromStartAsync(_isNew ? new StringPage(model) : new TreePage(model));
    }

    private void OnNetworkTapped(object? sender, TappedEventArgs e)
    {
        var network = (WifiNetwork)((BindableObject)sender!).BindingContext;
        _model.Network = network.Name;
        if (!network.Open) PasswordEntry.Focus();
    }

    private void OnShowClicked(object? sender, EventArgs e)
    {
        PasswordEntry.IsPassword = !PasswordEntry.IsPassword;
        ShowButton.Text = PasswordEntry.IsPassword ? Text.Of("Show") : Text.Of("Hide");
    }

    private async void OnCopyClicked(object? sender, EventArgs e)
    {
        await Clipboard.Default.SetTextAsync(_model.OwnNetwork?.OwnPassword);
        CopyButton.Text = Text.Of("Copied");
    }

    private void OnWifiClicked(object? sender, EventArgs e) => PhoneServices.OpenWifiSettings();
}
