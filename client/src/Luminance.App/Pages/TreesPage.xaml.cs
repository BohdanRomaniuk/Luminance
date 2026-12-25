using System.ComponentModel;
using Luminance.Core.Effects;
using Luminance.Device;
using Luminance.ViewModels.Effects;
using Luminance.ViewModels.Trees;
using Effect = Luminance.Core.Effects.Effect;

namespace Luminance.App.Pages;

/// <summary>The first page: all known trees, or a welcome if there are none.</summary>
public partial class TreesPage : WatchingPage
{
    private static readonly string[] Shown = ["candycane", "fire", "aurora", "spiral", "twinkle", "rings"];

    private readonly TreesViewModel _model = new(App.Trees);

    public TreesPage()
    {
        InitializeComponent();
        BindingContext = _model;
        _model.PropertyChanged += OnModelChanged;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TreesViewModel.IsEmpty)) Welcome.IsAnimated = _model.IsEmpty;
    }

    protected override async Task WatchAsync(CancellationToken cancel)
    {
        if (App.Trees.All.Any(t => !t.IsDemo)) await PhoneServices.MayUseNetworkAsync();
        await Task.WhenAll(_model.WatchAsync(cancel), WelcomeAsync(cancel));
    }

    /// <summary>One effect after another on the page without trees.</summary>
    private async Task WelcomeAsync(CancellationToken cancel)
    {
        var picture = new TreePicture();
        Welcome.Picture = picture;
        for (int i = 0; ; i = (i + 1) % Shown.Length)
        {
            Effect effect = Effect.ByKey(Shown[i])!;
            picture.Play(new EffectState { Key = effect.Key, Params = [.. effect.Params.Select(p => new ParamState { Key = p.Key, Value = p.Initial })] }, "", null);
            await Task.Delay(TimeSpan.FromSeconds(7), cancel);
        }
    }

    private async void OnAddClicked(object? sender, EventArgs e) => await Navigation.PushAsync(new AddTreePage());

    private void OnDemoClicked(object? sender, EventArgs e)
    {
        var add = new AddTreeViewModel(App.Trees);
        add.Added += async tree => await Navigation.PushAsync(new TreePage(new TreeViewModel(tree, App.Trees)));
        add.AddDemoCommand.Execute(null);
    }

    private async void OnCardTapped(object? sender, TappedEventArgs e) => await Navigation.PushAsync(new TreePage(_model.Open(CardOf(sender))));

    private void OnSwitchClicked(object? sender, EventArgs e) => _model.SwitchCommand.Execute(CardOf(sender));

    private static TreeCard CardOf(object? sender) => (TreeCard)((BindableObject)sender!).BindingContext;
}
