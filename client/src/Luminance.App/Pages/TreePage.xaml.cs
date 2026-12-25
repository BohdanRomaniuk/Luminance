using System.Collections.ObjectModel;
using System.ComponentModel;
using Luminance.ViewModels;
using Luminance.ViewModels.Effects;
using Luminance.ViewModels.Trees;

namespace Luminance.App.Pages;

/// <summary>One tree: a live preview, on and off, brightness, and all effects.</summary>
public partial class TreePage : WatchingPage
{
    private readonly TreeViewModel _model;
    private readonly ObservableCollection<EffectGroup> _shown = [];

    public TreePage(TreeViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
        BindableLayout.SetItemsSource(EffectList, _shown);
        model.PropertyChanged += OnModelChanged;
        ShowGroups();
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

    protected override void OnClosed()
    {
        _model.PropertyChanged -= OnModelChanged;
        _model.Dispose();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TreeViewModel.Groups)) ShowGroups();
    }

    /// <summary>One group after another: all pictures at once would stop the page for a moment.</summary>
    private async void ShowGroups()
    {
        IReadOnlyList<EffectGroup> groups = _model.Groups;
        _shown.Clear();
        foreach (EffectGroup group in groups)
        {
            await Task.Delay(20);
            if (groups != _model.Groups) return;    // there is a newer list
            _shown.Add(group);
        }
    }

    private async void OnEffectTapped(object? sender, TappedEventArgs e)
    {
        var item = (EffectItem)((BindableObject)sender!).BindingContext;
        if (item == _model.Current && _model.IsOn) await AdjustAsync();    // the button for it may be out of sight
        else _model.ShowCommand.Execute(item);
    }

    private async void OnAdjustClicked(object? sender, EventArgs e) => await AdjustAsync();

    private async Task AdjustAsync()
    {
        if (_model.Current is { } effect && Navigation.NavigationStack.LastOrDefault() == this) await Navigation.PushAsync(new EffectPage(new EffectViewModel(_model, effect)));
    }

    private async void OnMapClicked(object? sender, EventArgs e) => await Navigation.PushAsync(new MapPage(_model));
    private async void OnScanClicked(object? sender, EventArgs e) => await Navigation.PushAsync(new ScanPage(_model));
    private async void OnSettingsClicked(object? sender, EventArgs e) => await Navigation.PushAsync(new SettingsPage(_model));
    private void OnWifiClicked(object? sender, EventArgs e) => PhoneServices.OpenWifiSettings();
}
