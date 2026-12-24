using Luminance.App.Pages;
using Luminance.ViewModels.Trees;

namespace Luminance.App;

public partial class App : Application
{
    public App() => InitializeComponent();

    /// <summary>The trees this phone knows.</summary>
    internal static KnownTrees Trees { get; } = new(new TreeStore(), PhoneServices.CreateNetwork());

    protected override Window CreateWindow(IActivationState? activationState) => new(new NavigationPage(new TreesPage()));
}
