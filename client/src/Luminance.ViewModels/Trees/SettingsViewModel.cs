using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Core.Mapping;
using Luminance.Device;

namespace Luminance.ViewModels.Trees;

/// <summary>The page with the settings of a tree. Every change is sent at once.</summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private const int LongestName = 48;    // bytes the controller stores

    /// <summary>To choose from: how long an effect is shown when they change in turn, in seconds.</summary>
    private static readonly int[] Turns = [15, 30, 60, 120, 300, 900, 1800, 3600];

    public SettingsViewModel(TreeViewModel tree)
    {
        Tree = tree;
        tree.PropertyChanged += OnTreeChanged;
    }

    public TreeViewModel Tree { get; }

    private ControllerSettings? Settings => Tree.Settings;

    /// <summary>False until the settings have arrived.</summary>
    public bool IsLoaded => Settings is not null;

    public string Name => Settings?.Name ?? "";

    /// <summary>Changes the name of the tree; an empty one is not taken.</summary>
    public void Rename(string name)
    {
        if (name.Trim().Cut(LongestName).TrimEnd() is { Length: > 0 } text && text != Name) Tree.Change("name", text);
        else OnPropertyChanged(nameof(Name));    // back to what it was
    }

    // ---- LED string and power ----

    public string Leds => Number("leds");
    public string SupplyMa => Number("supplyMa");
    public string Windings => Number("windings");
    public IReadOnlyList<string> Orders => Settings?.Orders ?? [];
    public IReadOnlyList<int> Pins => Settings?.LedPins ?? [];

    /// <summary>Whether the number of windings matters: only as long as the places of the LEDs are guessed.</summary>
    public bool NeedsWindings => Tree.NeedsScan;

    public int Order
    {
        get => Settings?["order"] ?? 0;
        set => Set("order", value);
    }

    public int PinIndex
    {
        get => Pins.ToList().IndexOf(Settings?["pinLed"] ?? 0);
        set { if (value >= 0 && value < Pins.Count) Set("pinLed", Pins[value]); }
    }

    /// <summary>
    /// Takes over a number that was typed in, held between the limits of the setting. Another text is dropped.
    /// </summary>
    public void SetNumber(string key, string text)
    {
        if (Settings?.Range.GetValueOrDefault(key) is [var lowest, var highest] && int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int value))
            Set(key, Math.Clamp(value, lowest, highest));
        OnPropertyChanged(string.Empty);
    }

    private string Number(string key) => Settings?[key].ToString(CultureInfo.CurrentCulture) ?? "";

    private void Set(string key, int value)
    {
        if (Settings is null || value < 0 || value == Settings[key]) return;
        Tree.Change(key, value);
        OnPropertyChanged(string.Empty);
    }

    /// <summary>First LED red, second green, third blue, last one white: shows whether number and order of colours are right.</summary>
    [RelayCommand]
    private Task ShowOrderAsync() => Tree.AskAsync(c => c.ShowTestAsync(TestPicture.Order, seconds: 60));

    // ---- by itself ----

    public bool Timer
    {
        get => Settings?["timer"] == 1;
        set => Set("timer", value ? 1 : 0);
    }

    public TimeSpan TimerOn
    {
        get => TimeSpan.FromMinutes(Settings?["timerOn"] ?? 0);
        set => Set("timerOn", (int)value.TotalMinutes);
    }

    public TimeSpan TimerOff
    {
        get => TimeSpan.FromMinutes(Settings?["timerOff"] ?? 0);
        set => Set("timerOff", (int)value.TotalMinutes);
    }

    public bool Rotate
    {
        get => Settings?["rotate"] == 1;
        set => Set("rotate", value ? 1 : 0);
    }

    public IReadOnlyList<string> RotateChoices { get; } =
        [.. Turns.Select(s => s < 60 ? Text.Of("{0} s", s) : s < 3600 ? Text.Of("{0} min", s / 60) : Text.Of("{0} h", s / 3600))];

    public int RotateIndex
    {
        get
        {
            int seconds = Settings?["rotateS"] ?? 60;
            return Enumerable.Range(0, Turns.Length).MinBy(i => Math.Abs(Turns[i] - seconds));
        }
        set { if (value >= 0) Set("rotateS", Turns[value]); }
    }

    /// <summary>Seconds of blending from one effect to the next.</summary>
    public double Blend
    {
        get => (Settings?["blendMs"] ?? 0) / 1000.0;
        set => Set("blendMs", (int)Math.Round(value * 10) * 100);
    }

    public string BlendLabel => Text.Of("{0} s", Blend.ToString("0.0", CultureInfo.CurrentCulture));

    // ---- system ----

    public string TimeZone => Settings?.TimeZone ?? "";

    /// <summary>Sets the clock of the tree to the time zone of this phone.</summary>
    [RelayCommand]
    private Task TakeTimeZoneAsync() => Tree.AskAsync(async c =>
    {
        Tree.Change("timeZone", TimeZoneRule.For(TimeZoneInfo.Local, DateTime.Now.Year));
        await c.SetClockAsync(DateTimeOffset.UtcNow);
    });

    public string WifiState => Tree.Status?.Wifi switch
    {
        null => "",
        { State: JoinState.Connected } w => Text.Of("Connected to {0}, address {1}", w.Name, w.Ip ?? "?"),
        { State: JoinState.Connecting } w => Text.Of("Connecting to {0}…", w.Name),
        { OwnName: var own } => Text.Of("Not in a home Wi-Fi; own network {0}", own),
    };

    /// <summary>One line about the health of the controller.</summary>
    public string System => Tree.Status is { } s
        ? Text.Of("Firmware {0}, {1} pictures a second, {2} of {3} mA, running for {4}", s.Version, s.Fps, s.Milliamps, s.LimitMa, Duration(s.Uptime))
        : "";

    public bool IsLimited => Tree.Status?.Limited == true;

    public string MapState => Tree.Status?.LayoutDims switch
    {
        MapView.AllSides => Text.Of("Scanned from several sides"),
        MapView.FrontOnly => Text.Of("Scanned from the front only"),
        _ => Text.Of("Not scanned yet: the positions of the LEDs are guessed"),
    };

    [RelayCommand]
    private Task IdentifyAsync() => Tree.AskAsync(c => c.ShowTestAsync(TestPicture.Identify, seconds: 5));

    [RelayCommand]
    private Task RestartAsync() => Tree.AskAsync(c => c.RestartAsync());

    private static string Duration(long seconds) => seconds switch
    {
        < 3600 => Text.Of("{0} min", seconds / 60),
        < 2 * 86400 => Text.Of("{0} h", seconds / 3600),
        _ => Text.Of("{0} days", seconds / 86400),
    };

    private void OnTreeChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TreeViewModel.Settings):
                OnPropertyChanged(string.Empty);    // all of them
                break;
            case nameof(TreeViewModel.Status):
                // Every two seconds: must not touch a field somebody is typing in.
                OnPropertyChanged(nameof(WifiState));
                OnPropertyChanged(nameof(System));
                OnPropertyChanged(nameof(IsLimited));
                OnPropertyChanged(nameof(MapState));
                break;
            case nameof(TreeViewModel.NeedsScan):
                OnPropertyChanged(nameof(NeedsWindings));
                break;
        }
    }

    public void Dispose() => Tree.PropertyChanged -= OnTreeChanged;
}
