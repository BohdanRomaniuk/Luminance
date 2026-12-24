using Luminance.ViewModels;
using Luminance.ViewModels.Trees;

namespace Luminance.App.Pages;

/// <summary>Everything about a tree that is changed rarely.</summary>
public partial class SettingsPage : WatchingPage
{
    private readonly TreeViewModel _tree;
    private readonly SettingsViewModel _model;

    public SettingsPage(TreeViewModel tree)
    {
        InitializeComponent();
        _tree = tree;
        BindingContext = _model = new SettingsViewModel(tree);
        bool demo = tree.Tree.IsDemo;
        WifiButton.IsVisible = PageButton.IsVisible = !demo;
        ShareButton.IsVisible = !demo && LastScan.Exists;
    }

    protected override Task WatchAsync(CancellationToken cancel) => _tree.WatchAsync(cancel);

    protected override void OnClosed() => _model.Dispose();

    private void OnNameCompleted(object? sender, EventArgs e) => _model.Rename(((Entry)sender!).Text);
    private void OnNameUnfocused(object? sender, FocusEventArgs e) => _model.Rename(((Entry)sender!).Text);
    private void OnNumberCompleted(object? sender, EventArgs e) => Take(sender);
    private void OnNumberUnfocused(object? sender, FocusEventArgs e) => Take(sender);

    private void Take(object? sender)
    {
        var entry = (Entry)sender!;
        _model.SetNumber(entry.ClassId, entry.Text);
    }

    private async void OnMapClicked(object? sender, EventArgs e) => await Navigation.PushAsync(new MapPage(_tree));

    private async void OnShareClicked(object? sender, EventArgs e)
    {
        ShareButton.IsEnabled = false;
        try
        {
            await LastScan.ShareAsync(Text.Of("Photos of the last scan"));
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _tree.Problem = problem.Message;
        }
        ShareButton.IsEnabled = true;
    }

    private async void OnWifiClicked(object? sender, EventArgs e) =>
        await Navigation.PushAsync(new SetupPage(new SetupViewModel(App.Trees, _tree.Tree.Address, null), isNew: false));

    private async void OnPageClicked(object? sender, EventArgs e) => await Launcher.Default.OpenAsync($"http://{_tree.Tree.Address}/");

    private async void OnForgetClicked(object? sender, EventArgs e)
    {
        if (!await DisplayAlertAsync(Text.Of("Remove this tree?"), Text.Of("The controller keeps its settings and the positions of its LEDs. It can be added again at any time."), Text.Of("Remove"), Text.Of("Cancel"))) return;
        App.Trees.Forget(_tree.Tree);
        await Navigation.PopToRootAsync();
    }
}
