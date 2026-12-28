using Luminance.ViewModels;
using Luminance.ViewModels.Trees;

namespace Luminance.App.Pages;

/// <summary>The ways to a tree: a new controller, one in the Wi-Fi, one by its address, or the demonstration.</summary>
public partial class AddTreePage : WatchingPage
{
    private readonly AddTreeViewModel _model = new(App.Trees);

    public AddTreePage()
    {
        InitializeComponent();
        BindingContext = _model;
        JoinPanel.IsVisible = _model.CanJoin;
        ByHandPanel.IsVisible = !_model.CanJoin;
        _model.Added += async tree => await Navigation.GoFromStartAsync(new TreePage(new TreeViewModel(tree, App.Trees)));
        _model.Joined += async setup => await Navigation.PushAsync(new SetupPage(setup));
    }

    protected override async Task WatchAsync(CancellationToken cancel)
    {
        if (await PhoneServices.MayUseNetworkAsync()) await _model.SearchAsync(cancel);
        else _model.Problem = Text.Of("Android does not let the application speak to devices in your Wi-Fi. Allow it in the settings of the phone.");
    }

    private void OnPasswordClicked(object? sender, EventArgs e) => PasswordPanel.IsVisible = !PasswordPanel.IsVisible;
    private void OnByHandClicked(object? sender, EventArgs e) => ByHandPanel.IsVisible = !ByHandPanel.IsVisible;
    private void OnWifiClicked(object? sender, EventArgs e) => PhoneServices.OpenWifiSettings();
    private void OnFoundTapped(object? sender, TappedEventArgs e) => _model.AddFoundCommand.Execute((FoundController)((BindableObject)sender!).BindingContext);
}
