using System.ComponentModel;
using Luminance.ViewModels;
using Luminance.ViewModels.Scans;
using Luminance.ViewModels.Trees;

namespace Luminance.App.Pages;

/// <summary>Shows where every LED hangs, and lets single ones be corrected.</summary>
public partial class MapPage : WatchingPage
{
    private readonly TreeViewModel _tree;
    private readonly MapViewModel _model;

    public MapPage(TreeViewModel tree)
    {
        InitializeComponent();
        _tree = tree;
        BindingContext = _model = new MapViewModel(tree);
        GuessPanel.IsVisible = !_model.IsScanned;
        ScannedPanel.IsVisible = _model.IsScanned;
        Plan.Touched += _model.Select;
        Plan.Placed += _model.Place;
        _model.PropertyChanged += OnModelChanged;
    }

    protected override Task WatchAsync(CancellationToken cancel) => _tree.WatchAsync(cancel);

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MapViewModel.Selected)) return;
        Hint.IsVisible = !_model.HasSelected;
        if (!_model.HasSelected) Move(false);
    }

    private void OnMoveClicked(object? sender, EventArgs e) => Move(!Plan.IsMoving);

    private void Move(bool moving)
    {
        Plan.IsMoving = moving;
        MoveButton.Text = moving ? Text.Of("Done") : Text.Of("Move");
        MoveButton.BorderColor = (Color)Application.Current!.Resources[moving ? "Accent" : "Line"];
    }

    private async void OnScanClicked(object? sender, EventArgs e)
    {
        if (await SettleAsync()) await Navigation.PushAsync(new ScanPage(_tree));
    }

    protected override async void OnClosed()
    {
        _model.Select(null);
        if (!await SettleAsync()) _tree.Problem = _model.Problem;    // on the page that is visible now
    }

    /// <summary>Asks what is to become of corrections that are not stored yet. False if storing them has failed.</summary>
    private async Task<bool> SettleAsync()
    {
        if (!_model.HasChanges || Application.Current?.Windows[0].Page is not { } page) return true;
        if (await page.DisplayAlertAsync(Text.Of("Save the corrections?"), Text.Of("You have moved or switched off LEDs."), Text.Of("Save"), Text.Of("Discard")))
        {
            await _model.SaveCommand.ExecuteAsync(null);
        }
        else
        {
            _model.UndoCommand.Execute(null);
        }
        return !_model.HasChanges;
    }
}
