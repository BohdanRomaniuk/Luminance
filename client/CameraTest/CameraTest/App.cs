namespace CameraTest;

public sealed class App : Application
{
    // The page is dark on every phone, so the clock and the other symbols above it have to be light.
    public App() => UserAppTheme = AppTheme.Dark;

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var page = new TestPage();
        var window = new Window(page);
        window.Stopped += (_, _) => page.OnLeftScreen();
        return window;
    }
}
