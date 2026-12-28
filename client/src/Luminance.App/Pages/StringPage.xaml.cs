using Luminance.ViewModels.Trees;

namespace Luminance.App.Pages;

/// <summary>Asks once, after the set-up, what kind of LED string the tree has.</summary>
public partial class StringPage : WatchingPage
{
    private readonly TreeViewModel _tree;
    private readonly SettingsViewModel _model;

    public StringPage(TreeViewModel tree)
    {
        InitializeComponent();
        _tree = tree;
        BindingContext = _model = new SettingsViewModel(tree);
    }

    protected override Task WatchAsync(CancellationToken cancel) => _tree.WatchAsync(cancel);

    protected override void OnClosed() => _model.Dispose();    // the tree itself goes on to the next page

    private void OnNumberCompleted(object? sender, EventArgs e) => Take(sender);
    private void OnNumberUnfocused(object? sender, FocusEventArgs e) => Take(sender);

    private void Take(object? sender)
    {
        var entry = (Entry)sender!;
        _model.SetNumber(entry.ClassId, entry.Text);
    }

    private async void OnLaterClicked(object? sender, EventArgs e) => await Navigation.GoFromStartAsync(new TreePage(_tree));
    private async void OnScanClicked(object? sender, EventArgs e) => await Navigation.GoFromStartAsync(new TreePage(_tree), new ScanPage(_tree));
}
