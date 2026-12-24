using Luminance.Core.Code;

namespace Luminance.Device.Demo;

/// <summary>Scan mode of the <see cref="DemoController"/>.</summary>
internal sealed class DemoScanLink(DemoController controller, int leds, int level) : IScanLink
{
    private static readonly TimeSpan Way = TimeSpan.FromMilliseconds(25);    // there and back, and to the LEDs

    private readonly byte[]?[] _loaded = new byte[]?[20];
    private readonly int[] _levels = [20, 20, 20];
    private int _shown = -1;

    public int Leds => leds;
    public int Pictures => _loaded.Length;
    public int Level => level;

    public Task SetLevelsAsync(int red, int green, int blue, CancellationToken cancel)
    {
        (_levels[0], _levels[1], _levels[2]) = (Math.Clamp(red, 0, level), Math.Clamp(green, 0, level), Math.Clamp(blue, 0, level));
        Show();
        return Task.CompletedTask;
    }

    public Task LoadAsync(int picture, byte[] bits, CancellationToken cancel)
    {
        _loaded[picture] = [.. bits];
        return Task.CompletedTask;
    }

    public async Task<TimeSpan> ShowAsync(int picture, CancellationToken cancel)
    {
        if (_loaded[picture] is null) throw new ControllerException(ControllerProblem.NotUnderstood, $"Picture {picture} was not loaded.");
        await Task.Delay(Way / 2, cancel).ConfigureAwait(false);
        _shown = picture;
        TimeSpan since = Show();
        await Task.Delay(Way / 2, cancel).ConfigureAwait(false);
        return since;
    }

    private TimeSpan Show()
    {
        if (_shown < 0) return controller.Now;
        byte[] bits = _loaded[_shown]!;
        var colors = new byte[3 * leds];
        for (int led = 0; led < leds; ++led)
        {
            var color = (ScanColor)((bits[led >> 2] >> ((led & 3) * 2)) & 3);
            if (color != ScanColor.Dark) colors[3 * led + (int)color - 1] = (byte)_levels[(int)color - 1];
        }
        return controller.Show(this, colors);
    }

    public ValueTask DisposeAsync()
    {
        controller.End(this);
        return ValueTask.CompletedTask;
    }
}
