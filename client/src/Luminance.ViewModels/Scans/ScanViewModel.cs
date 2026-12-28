using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Core.Imaging;
using Luminance.Core.Mapping;
using Luminance.Device;
using Luminance.Device.Scanning;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Scans;

public enum ScanPhase
{
    /// <summary>What to prepare, and the warning.</summary>
    Introduction,

    /// <summary>The camera runs, and the user takes up position.</summary>
    Aiming,

    /// <summary>The pictures are being taken.</summary>
    Working,

    /// <summary>All sides have been seen.</summary>
    Enough,

    /// <summary>The map is in the controller.</summary>
    Finished,
}

/// <summary>The page that leads the user round the tree and makes the map.</summary>
public sealed partial class ScanViewModel : PageViewModel, IAsyncDisposable
{
    private static readonly TimeSpan HoldEvery = TimeSpan.FromSeconds(20);

    private readonly CancellationTokenSource _closed = new();
    private readonly Func<int, ScanRecord?> _newRecord;
    private readonly TreeViewModel _tree;
    private readonly Stack<float?> _turns = new();    // of the phone, as its own sensors saw them when the views were taken
    private IScanLink? _link;
    private Scanner? _scanner;
    private ScanSession? _session;
    private ScanRecord? _record;
    private Task _saving = Task.CompletedTask;
    private IPhotoSource? _camera;

    /// <param name="newRecord">Starts the record of the photos for a tree with so many LEDs; may give null.</param>
    public ScanViewModel(TreeViewModel tree, Func<int, ScanRecord?>? newRecord = null)
    {
        _tree = tree;
        _newRecord = newRecord ?? (_ => null);
        Explain();
    }

    public TreeViewModel Tree => _tree;

    /// <summary>The map of the finished scan is stored in the controller.</summary>
    public event Action? Finished;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TakeCommand), nameof(FinishCommand), nameof(TakeBackCommand))]
    [NotifyPropertyChangedFor(nameof(IsIntroduction), nameof(IsAiming), nameof(IsWorking), nameof(CanFinish))]
    public partial ScanPhase Phase { get; private set; }

    public bool IsIntroduction => Phase == ScanPhase.Introduction;
    public bool IsAiming => Phase is ScanPhase.Aiming or ScanPhase.Enough;
    public bool IsWorking => Phase == ScanPhase.Working;

    [ObservableProperty]
    public partial string Headline { get; private set; } = "";

    [ObservableProperty]
    public partial string Instruction { get; private set; } = "";

    /// <summary>Of the view that is being taken, 0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>"163 of 300 LEDs found", empty before the first view.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFound))]
    public partial string FoundLabel { get; private set; } = "";

    public bool HasFound => FoundLabel.Length > 0;

    /// <summary>Where the views were taken, in turns round the tree.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<float> Places { get; private set; } = [];

    /// <summary>Where the next one is wanted; null if there are enough.</summary>
    [ObservableProperty]
    public partial float? Target { get; private set; }

    /// <summary>Where the phone is now; null if it cannot tell.</summary>
    [ObservableProperty]
    public partial float? Here { get; private set; }

    public bool CanFinish => IsAiming && _session?.Result is not null;

    /// <summary>The user has read the introduction: darkens the tree and prepares the controller.</summary>
    /// <param name="camera">Already running.</param>
    public Task<bool> BeginAsync(IPhotoSource camera) => TryAsync(async () =>
    {
        _camera = camera;
        await ConnectAsync();
        _session = new ScanSession(_link!.Leds);
        _record = _newRecord(_link.Leds);
        Phase = ScanPhase.Aiming;
        Explain();
        _ = HoldAsync(_closed.Token);
    });

    /// <summary>
    /// Follows the phone on its way round the tree; to be called some times a second. The sensors of the phone
    /// drift away slowly, so the way is counted from the last view, of which the place is known exactly.
    /// </summary>
    public void Follow() => Here = Places.Count > 0 && _turns.TryPeek(out float? before) ? Places[^1] + _camera?.Viewpoint.Turn - before : null;

    /// <summary>Takes the pictures of one view.</summary>
    [RelayCommand(CanExecute = nameof(IsAiming))]
    private Task TakeAsync() => TryAsync(async () =>
    {
        ScanPhase before = Phase;
        Phase = ScanPhase.Working;
        Headline = Text.Of("Hold the phone still");
        Instruction = "";
        Progress = 0;
        string? problem = null;
        try
        {
            await _saving;    // uses the photos of the last view
            ScannedView view = await TakeViewAsync();
            problem = Judge(view.Reading);
            if (problem is null)
            {
                Headline = Text.Of("Calculating…");
                if (await _session!.AddAsync(view, _closed.Token)) _turns.Push(view.Viewpoint.Turn);
                else problem = Text.Of("This view does not fit the ones before and was left out. Take one from halfway between.");
            }
            _saving = SaveAsync(_scanner!.Photos, view.Viewpoint, _scanner.Levels, used: problem is null);
            await _scanner.ShowFoundAsync(_session!.Found, _closed.Token);
        }
        catch (NoLightException)
        {
            problem = Text.Of("The camera does not see the LEDs. Do they shine red now? Then point the phone at them.");
        }
        catch (NoPhotoException)
        {
            problem = Text.Of("The camera delivers no pictures. Close other applications that use it, then try again.");
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            Phase = before;
        }
        Explain();
        Problem = problem;
    });

    /// <summary>Keeps the photos for a later look at them. Only a help: a full memory does not stop the scan.</summary>
    private Task SaveAsync(IReadOnlyList<Photo> photos, Viewpoint viewpoint, IReadOnlyList<int> levels, bool used) => Task.Run(() =>
    {
        try
        {
            if (used) _record?.Add(photos, viewpoint, levels);
            else _record?.AddRefused(photos, viewpoint, levels);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _record = null;
        }
    });

    /// <summary>A view, with one more attempt if the connection has been lost since the last one.</summary>
    private async Task<ScannedView> TakeViewAsync()
    {
        var progress = new Progress<ScanStep>(step => Progress = step.Stage switch
        {
            ScanStage.Adjusting => 0.05,
            ScanStage.Pictures => 0.1 + 0.85 * step.Picture / Core.Code.ScanSeries.Pictures,
            _ => 1,
        });
        try
        {
            return await _scanner!.TakeViewAsync(progress, _closed.Token);
        }
        catch (ControllerException)
        {
            await ConnectAsync();
            return await _scanner!.TakeViewAsync(progress, _closed.Token);
        }
    }

    /// <summary>Drops the last view, for instance because somebody walked through the picture.</summary>
    [RelayCommand(CanExecute = nameof(CanFinish))]
    private Task TakeBackAsync() => TryAsync(async () =>
    {
        await _saving;
        await _session!.RemoveLastAsync(_closed.Token);
        _turns.TryPop(out _);
        _record?.RemoveLast();
        await _scanner!.ShowFoundAsync(_session.Found, _closed.Token);
        Explain();
    });

    /// <summary>Sends the map to the controller.</summary>
    [RelayCommand(CanExecute = nameof(CanFinish))]
    private async Task FinishAsync()
    {
        if (!await TryAsync(async () =>
        {
            LedMap map = _session!.Result!.Map;
            await _saving;
            await DisconnectAsync();
            await _tree.Controller.SendMapAsync(map);
            await _tree.RefreshAsync();
        })) return;
        Phase = ScanPhase.Finished;
        Finished?.Invoke();
    }

    /// <summary>The map as it is now, with the views taken so far.</summary>
    public MapResult? Result => _session?.Result;

    private async Task ConnectAsync()
    {
        await DisconnectAsync();
        _link = await _tree.Controller.StartScanAsync(_closed.Token);
        _scanner = new Scanner(_link, _camera!);
        await _scanner.PrepareAsync(_closed.Token);
        await _scanner.HoldAsync(_closed.Token);
        await _scanner.ShowFoundAsync(_session?.Found ?? new HashSet<int>(), _closed.Token);
    }

    private async Task DisconnectAsync()
    {
        if (_link is not { } link) return;
        _link = null;
        await link.DisposeAsync();
    }

    // While the user walks round the tree, the controller must know that somebody is still there.
    private async Task HoldAsync(CancellationToken cancel)
    {
        try
        {
            while (true)
            {
                await Task.Delay(HoldEvery, cancel);
                if (!IsAiming || IsBusy || _link is null) continue;
                try
                {
                    await _scanner!.HoldAsync(cancel);
                }
                catch (ControllerException)
                {
                    // The next view connects again.
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static string? Judge(ViewReading reading) => reading.Quality switch
    {
        ViewQuality.Good => null,
        ViewQuality.TooFewSpots => Text.Of("Only few LEDs were seen. Is the whole tree in the picture?"),
        ViewQuality.Shaken => Text.Of("The phone has moved too much. Lean it against something, or hold it with both hands."),
        _ => Text.Of("The colours could not be read. Switch off other lights that blink, and keep people out of the picture."),
    };

    /// <summary>Tells the user what to do next.</summary>
    private void Explain()
    {
        if (_session?.Result is not { } result)
        {
            FoundLabel = "";
            Places = [];
            Target = _session is null ? null : 0f;
            if (Phase != ScanPhase.Introduction) Phase = ScanPhase.Aiming;
            Headline = Text.Of("Stand in front of the tree");
            Instruction = Text.Of("Go so far away that all lights are in the picture. This view will be the front of the tree.");
            return;
        }

        FoundLabel = Text.Of("{0} of {1} LEDs found", result.Seen, result.Map.Count);
        Places = [.. result.Places.Where(p => p is not null).Select(p => p!.Value.Turn)];
        Target = _session.Next();
        Phase = Target is null ? ScanPhase.Enough : ScanPhase.Aiming;
        if (Target is { } target)
        {
            // Counted from where the last view was taken; to the right is positive.
            float way = target - (result.Places[^1] is { } last ? last.Turn : 0f);
            way -= MathF.Round(way);
            string side = way < 0 ? Text.Of("to the left") : Text.Of("to the right");
            Headline = MathF.Abs(way) switch
            {
                < 0.17f => Text.Of("Go a little {0}", side),
                < 0.35f => Text.Of("Go a quarter round the tree {0}", side),
                _ => Text.Of("Go to the other side of the tree"),
            };
            Instruction = Text.Of("Green LEDs are found, red ones are still missing. If you cannot go there, finish now: the views so far are enough for most effects.");
        }
        else
        {
            Headline = Text.Of("The tree is seen from all sides");
            Instruction = result.Coverage < 0.97
                ? Text.Of("Red LEDs are still missing. One more view from their side finds them; otherwise they are placed between their neighbours.")
                : Text.Of("You can finish now. Further views from between the others make the positions still more exact.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _closed.CancelAsync();
        await DisconnectAsync();
    }
}
