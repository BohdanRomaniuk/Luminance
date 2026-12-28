namespace Luminance.App.Pages;

/// <summary>A page that keeps in touch with a controller, but only as long as somebody can see it.</summary>
public abstract class WatchingPage : ContentPage
{
    private CancellationTokenSource? _visible;
    private Window? _window;

    /// <summary>Runs until the page is left or the application goes to the background.</summary>
    protected abstract Task WatchAsync(CancellationToken cancel);

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _window = Window;
        if (_window is not null)
        {
            _window.Stopped += OnStopped;
            _window.Resumed += OnResumed;
        }
        Begin();
    }

    protected override void OnDisappearing()
    {
        if (_window is not null)
        {
            _window.Stopped -= OnStopped;
            _window.Resumed -= OnResumed;
            _window = null;
        }
        End();
        PhoneServices.HideKeyboard();
        base.OnDisappearing();
    }

    /// <summary>The page has been left for good.</summary>
    protected virtual void OnClosed()
    {
    }

    protected override void OnParentChanged()
    {
        base.OnParentChanged();
        if (Parent is null) OnClosed();
    }

    private void OnStopped(object? sender, EventArgs e) => End();
    private void OnResumed(object? sender, EventArgs e) => Begin();

    private async void Begin()
    {
        End();
        var visible = _visible = new CancellationTokenSource();
        try
        {
            await WatchAsync(visible.Token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void End()
    {
        _visible?.Cancel();
        _visible = null;
    }
}
