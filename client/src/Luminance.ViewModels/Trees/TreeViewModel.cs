using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Core.Films;
using Luminance.Core.Mapping;
using Luminance.Device;
using Luminance.ViewModels.Effects;

namespace Luminance.ViewModels.Trees;

/// <summary>
/// One tree: what it does, and everything that can be changed about it. The pages for the effects,
/// the settings and the map of the tree all work on this.
/// </summary>
public sealed partial class TreeViewModel : PageViewModel, IDisposable
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(1.5);
    private const int FailuresUntilOffline = 2;

    private readonly KnownTrees _trees;
    private readonly LatestOnly _sender;
    private readonly Dictionary<string, string> _settingsToSend = [];
    private readonly List<EffectChoice> _effectsToSend = [];
    private DateTime _changedAt;
    private int _rev = -1, _failures;
    private (uint Id, int Leds, int Windings) _mapOf;
    private bool _following;
    private int _filmsUnderWay;

    public TreeViewModel(KnownTree tree, KnownTrees trees)
    {
        _trees = trees;
        _sender = new LatestOnly(e =>
        {
            _settingsToSend.Clear();
            _effectsToSend.Clear();
            _rev = -1;    // the page shows something the tree does not do: everything is fetched anew
            Problem = Explain(e);
        });
        Tree = tree;
        Name = tree.Name;
        Controller = trees.Open(tree.Address);
        Films.Changed += UseFilms;
    }

    public KnownTree Tree { get; private set; }
    public IController Controller { get; private set; }

    /// <summary>For the preview.</summary>
    public TreePicture Picture { get; } = new();

    /// <summary>The user's own pictures.</summary>
    public FilmShelf Films { get; } = new();

    [ObservableProperty]
    public partial string Name { get; private set; }

    /// <summary>One line about what the tree does now.</summary>
    [ObservableProperty]
    public partial string State { get; private set; } = "";

    /// <summary>Null until the first answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnswered))]
    public partial ControllerStatus? Status { get; private set; }

    /// <summary>Whether the map of the tree is known, and not only the one the preview begins with.</summary>
    public bool HasAnswered => Status is not null;

    [ObservableProperty]
    public partial ControllerSettings? Settings { get; private set; }

    [ObservableProperty]
    public partial EffectCatalogue? Catalogue { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOffline))]
    public partial bool IsOnline { get; private set; }

    /// <summary>True only after some attempts, not while the first answer is still awaited.</summary>
    public bool IsOffline => !IsOnline && _failures >= FailuresUntilOffline;

    /// <summary>Whether the places of the LEDs are only a guess so far.</summary>
    [ObservableProperty]
    public partial bool NeedsScan { get; private set; }

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    /// <summary>In percent.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BrightnessLabel))]
    public partial double Brightness { get; set; } = 50;

    public string BrightnessLabel => string.Create(CultureInfo.CurrentCulture, $"{Math.Round(Brightness)} %");

    [ObservableProperty]
    public partial IReadOnlyList<EffectGroup> Groups { get; private set; } = [];

    /// <summary>The effect of the tree.</summary>
    [ObservableProperty]
    public partial EffectItem? Current { get; private set; }

    private IEnumerable<EffectItem> Items => Groups.SelectMany(g => g.Effects);

    /// <summary>Keeps in touch with the tree until it is cancelled: as long as one of its pages is visible.</summary>
    public async Task WatchAsync(CancellationToken cancel)
    {
        using IDisposable? wifi = await HoldWifiAsync(cancel);
        try
        {
            while (true)
            {
                await RefreshAsync(cancel);
                await Task.Delay(Pause, cancel);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// A tree without home Wi-Fi is reached through its own network. The phone must not leave that for the mobile network.
    /// </summary>
    /// <returns>Null if the tree needs no such thing.</returns>
    public async Task<IDisposable?> HoldWifiAsync(CancellationToken cancel) => Tree.IsAlone ? await _trees.Network.HoldWifiAsync(cancel) : null;

    /// <summary>Asks the tree what it does. Problems show up as <see cref="IsOffline"/>.</summary>
    public async Task RefreshAsync(CancellationToken cancel = default)
    {
        try
        {
            ControllerStatus status = await Controller.GetStatusAsync(cancel);
            if (status.Rev != _rev && !Changing)
            {
                ControllerSettings settings = await Controller.GetSettingsAsync(cancel);
                EffectCatalogue catalogue = await Controller.GetEffectsAsync(cancel);
                FilmList? films = catalogue.Effects.Any(e => e.Key == EffectItem.FilmKey) ? await Controller.GetFilmsAsync(cancel) : null;    // an older firmware keeps none
                if (!Changing)
                {
                    (Settings, Catalogue, _rev) = (settings, catalogue, catalogue.Rev);
                    if (films is not null) Films.Follow(films);
                }
            }
            await UpdateMapAsync(status, cancel);
            if (!status.ClockSet) await Controller.SetClockAsync(DateTimeOffset.UtcNow, cancel);
            _failures = 0;
            IsOnline = true;
            Tree = _trees.Remember(status, Tree.Address);
            Follow(status);
            await Films.LoadAsync(Controller, FilmEffect?.FilmPlace ?? 0, cancel);
        }
        catch (ControllerException)
        {
            if (++_failures == FailuresUntilOffline)
            {
                IsOnline = false;
                OnPropertyChanged(nameof(IsOffline));
                State = Text.Of("No answer from the controller…");
                await SearchAsync(cancel);
            }
        }
    }

    /// <summary>The router may have given the controller another address.</summary>
    [RelayCommand]
    private async Task SearchAsync(CancellationToken cancel)
    {
        IsBusy = true;
        try
        {
            if (await _trees.FindAgainAsync(Tree, cancel) is not { } found || found.Address == Tree.Address) return;
            Tree = found;
            Controller.Dispose();
            Controller = _trees.Open(found.Address);
            _rev = -1;
            _failures = 0;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Own changes are not to be undone by an answer that was given before they arrived.
    private bool Changing => _sender.Busy || _filmsUnderWay > 0 || DateTime.UtcNow - _changedAt < Settling;

    private void Follow(ControllerStatus status)
    {
        Status = status;
        Name = status.Name;
        NeedsScan = status.LayoutId == 0;
        if (Changing || Settings is null || Catalogue is null) return;

        _following = true;
        IsOn = status.On;
        Brightness = status.Brightness;
        UpdateEffects(status.Effect);
        _following = false;
        UpdateState();
    }

    private void UpdateState()
    {
        State = Status?.Showing switch
        {
            "scan" => Text.Of("Scan in progress"),
            "drawing" => Text.Of("A picture is being drawn"),
            not (null or "none") => Text.Of("Test picture"),
            _ when !IsOn => Text.Of("Off"),
            _ => Current?.Name ?? "",
        };
        Picture.IsOn = IsOn;
    }

    private void UpdateEffects(string current)
    {
        // The same effects as before keep their places in the list, only their values are new.
        if (!Items.OrderBy(i => i.Number).Select(i => i.Key).SequenceEqual(Catalogue!.Effects.Select(e => e.Key)))
        {
            Groups = [.. Catalogue.Effects.Select((e, i) => new EffectItem(i, e)).GroupBy(i => i.State.Group)
                .Select(g => new EffectGroup(Text.Of(g.Key), [.. g]))];
        }
        foreach (EffectItem item in Items)
        {
            item.State = Catalogue.Effects[item.Number];
            item.IsFavourite = (Settings!["favourites"] >> item.Number & 1) != 0;
            item.IsInTurn = item.IsFavourite && Settings["rotate"] != 0;
        }
        SetCurrent(Items.FirstOrDefault(i => i.Key == current));
    }

    private void SetCurrent(EffectItem? current)
    {
        foreach (EffectItem item in Items) item.IsCurrent = item == current;
        Current = current;
        Play();
    }

    private void Play()
    {
        Picture.Play(Current?.State, Catalogue?.Text ?? "", Current?.Film);
        UseFilms();
    }

    private EffectItem? FilmEffect => Items.FirstOrDefault(i => i.IsFilm);

    // The preview and the small picture in the list show what the chosen place stands for.
    private void UseFilms()
    {
        if (FilmEffect is not { } item) return;
        item.Film = Films.At(item.FilmPlace);
        if (item == Current && Picture.Player is { } player) player.Film = item.Film;
    }

    private async Task UpdateMapAsync(ControllerStatus status, CancellationToken cancel)
    {
        (uint, int, int) wanted = (status.LayoutId, status.Leds, Settings?["windings"] ?? 10);
        if (wanted == _mapOf) return;
        LedMap? map = status.LayoutId == 0 ? null : await Controller.GetMapAsync(cancel);
        Picture.Map = map ?? LedMap.Guess(Math.Max(status.Leds, 1), wanted.Item3);
        _mapOf = wanted;
        OnPropertyChanged(nameof(Picture));
    }

    // ---- changes by the user ----

    partial void OnIsOnChanged(bool value)
    {
        if (_following) return;
        Change("on", value ? 1 : 0);
        UpdateState();
    }

    partial void OnBrightnessChanged(double value)
    {
        if (!_following) Change("brightness", (int)Math.Round(value));
    }

    /// <summary>Changes a setting by its key.</summary>
    public void Change(string key, int value)
    {
        if (Settings is not null) Settings.Values[key] = value;
        Change(key, value.ToString(CultureInfo.InvariantCulture));
    }

    public void Change(string key, string value)
    {
        _settingsToSend[key] = value;
        Send();
    }

    /// <summary>Lets the tree show an effect.</summary>
    [RelayCommand]
    private void Show(EffectItem item)
    {
        Begin(item);
        Queue(new EffectChoice(item.Key));
    }

    // Whatever is sent about an effect makes the controller show it, and switches the tree on.
    private void Begin(EffectItem item)
    {
        if (item == Current && IsOn) return;
        _following = true;
        IsOn = true;
        _following = false;
        SetCurrent(item);
        UpdateState();
    }

    /// <summary>Changes a value of an effect.</summary>
    internal void ChangeEffect(EffectItem item, string key, int value)
    {
        Keep(item, item.State with { Params = [.. item.State.Params.Select(p => p.Key == key ? p with { Value = value } : p)] });
        Begin(item);
        Picture.Player?.Set(key, value);
        if (key == EffectItem.FilmKey) UseFilms();
        Queue(new EffectChoice(item.Key, new Dictionary<string, int> { [key] = value }));
    }

    internal void ChangeText(EffectItem item, string text)
    {
        if (Catalogue is not null) Catalogue = Catalogue with { Text = text };
        Begin(item);
        if (Picture.Player is { } player) player.Text = text;
        Queue(new EffectChoice(item.Key, Text: text));
    }

    internal void ResetEffect(EffectItem item)
    {
        Keep(item, item.State with { Params = [.. item.State.Params.Select(p => p with { Value = p.Initial })] });
        Begin(item);
        Play();
        Queue(new EffectChoice(item.Key, Reset: true));
    }

    /// <summary>Stores a picture of the user's own in one of the places and lets the tree show it.</summary>
    /// <exception cref="ControllerException">It has not been stored.</exception>
    internal async Task KeepFilmAsync(EffectItem item, int slot, Film film)
    {
        await ChangeFilmsAsync(() => Controller.SendFilmAsync(slot, film));
        Films.Put(slot, film);
        ChangeEffect(item, EffectItem.FilmKey, slot);
    }

    /// <summary>Deletes a picture of the user's own; a failure is reported on the page.</summary>
    internal Task TryDeleteFilmAsync(int slot) => TryAsync(async () =>
    {
        await ChangeFilmsAsync(() => Controller.DeleteFilmAsync(slot));
        Films.Remove(slot);
    });

    // A list that was on its way at the same time does not know of the change.
    private async Task ChangeFilmsAsync(Func<Task> request)
    {
        ++_filmsUnderWay;
        try
        {
            await request();
        }
        finally
        {
            --_filmsUnderWay;
            _changedAt = DateTime.UtcNow;
        }
    }

    // The catalogue is fetched only when somebody else has changed something, so it has to know the own changes.
    private void Keep(EffectItem item, EffectState state)
    {
        if (Catalogue is not null) Catalogue = Catalogue with { Effects = [.. Catalogue.Effects.Select((e, i) => i == item.Number ? state : e)] };
        item.State = state;
    }

    internal void ChangeFavourite(EffectItem item, bool value)
    {
        item.IsFavourite = value;
        item.IsInTurn = value && Settings?["rotate"] == 1;
        int bits = Items.Where(i => i.IsFavourite).Sum(i => 1 << i.Number);
        Change("favourites", bits);
    }

    private void Queue(EffectChoice choice)
    {
        if (_effectsToSend is [.., var waiting])
        {
            bool same = waiting.Key == choice.Key && !choice.Reset, onlyShown = waiting is { Values: null, Text: null, Reset: false };
            if (same || onlyShown) _effectsToSend.RemoveAt(_effectsToSend.Count - 1);
            if (same)    // what waits for the same effect is sent together
            {
                var values = new Dictionary<string, int>(waiting.Values ?? new Dictionary<string, int>());
                foreach ((string key, int value) in choice.Values ?? new Dictionary<string, int>()) values[key] = value;
                choice = waiting with { Values = values.Count > 0 ? values : null, Text = choice.Text ?? waiting.Text };
            }
        }
        _effectsToSend.Add(choice);
        Send();
    }

    private void Send()
    {
        _changedAt = DateTime.UtcNow;
        Problem = null;
        _sender.Send(SendAsync);
    }

    private async Task SendAsync()
    {
        if (_settingsToSend.Count > 0)
        {
            var changes = new Dictionary<string, string>(_settingsToSend);
            _settingsToSend.Clear();
            ControllerSettings answer = await Controller.ChangeSettingsAsync(changes);
            foreach ((string key, string value) in _settingsToSend)    // changed again in the meantime
            {
                if (answer.Values.ContainsKey(key)) answer.Values[key] = int.Parse(value, CultureInfo.InvariantCulture);
            }
            Settings = answer;
            CountOwnChange(answer.Rev);
        }
        while (_effectsToSend is [var choice, ..])
        {
            _effectsToSend.RemoveAt(0);
            CountOwnChange(await Controller.ShowEffectAsync(choice));
        }
        _changedAt = DateTime.UtcNow;
    }

    // If the number has grown by more than one, somebody else has changed something as well: then everything is fetched anew.
    private void CountOwnChange(int rev)
    {
        if (rev == _rev + 1) _rev = rev;
    }

    /// <summary>Does something else with the controller; a failure is reported on the page.</summary>
    public Task<bool> AskAsync(Func<IController, Task> request) => TryAsync(() => request(Controller));

    /// <summary>Closes the connection, but not before the last change has reached the tree.</summary>
    public async void Dispose()
    {
        await _sender.Done;
        Controller.Dispose();
    }
}
