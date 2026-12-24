using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Core.Effects;
using Luminance.Core.Mapping;
using Luminance.Device;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Scans;

/// <summary>The page that shows where every LED hangs and lets single ones be corrected.</summary>
public sealed partial class MapViewModel : PageViewModel
{
    private const int Lit = 300;    // seconds a chosen LED shines on the tree

    private readonly TreeViewModel _tree;
    private readonly LatestOnly _sender;
    private readonly HashSet<int> _changed = [];
    private LedMap _stored;

    public MapViewModel(TreeViewModel tree)
    {
        _tree = tree;
        _sender = new LatestOnly(e => Problem = Explain(e));
        Map = _stored = tree.Picture.Map;
    }

    /// <summary>With the corrections made so far.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Groups), nameof(SelectedLabel), nameof(SelectedState), nameof(IsSelectedOff), nameof(SwitchLabel), nameof(HasChanges))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(UndoCommand))]
    public partial LedMap Map { get; private set; }

    /// <summary>Index of the LED that is looked at; it shines on the tree.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SelectedLabel), nameof(SelectedState), nameof(IsSelectedOff), nameof(SwitchLabel))]
    [NotifyCanExecuteChangedFor(nameof(MoveCommand), nameof(PutBetweenCommand), nameof(SwitchOffCommand))]
    public partial int? Selected { get; private set; }

    /// <summary>Whether the finger moves the chosen LED instead of the tree.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedState), nameof(MoveLabel))]
    public partial bool IsMoving { get; private set; }

    public bool HasSelected => Selected is not null;
    public bool HasChanges => _changed.Count > 0;

    /// <summary>Whether there is a scan at all, not only a guess.</summary>
    public bool IsScanned => _stored.View != MapView.Guessed;

    /// <summary>How well the tree is known.</summary>
    public IReadOnlyList<LedGroup> Groups => LedGroup.Of(Map);

    public string SelectedLabel => Selected is { } led ? Text.Of("LED {0}", led + 1) : "";

    public string SelectedState => Selected is not { } led ? "" : IsMoving ? Text.Of("Touch the place where it really hangs") : LedGroup.KindOf(Map[led].Flags) switch
    {
        LedKind.Off => Text.Of("switched off"),
        LedKind.ByHand => Text.Of("moved by hand"),
        LedKind.Between when Map[led].Flags.HasFlag(LedFlags.Unknown) => Text.Of("position unknown"),
        LedKind.Between => Text.Of("not seen, placed between its neighbours"),
        LedKind.OneSide => Text.Of("seen from one side, depth estimated"),
        _ => Text.Of("measured"),
    };

    public bool IsSelectedOff => Selected is { } led && Map[led].Flags.HasFlag(LedFlags.Off);

    /// <summary>What <see cref="MoveCommand"/> does next.</summary>
    public string MoveLabel => IsMoving ? Text.Of("Done") : Text.Of("Move");

    /// <summary>What <see cref="SwitchOffCommand"/> does next.</summary>
    public string SwitchLabel => IsSelectedOff ? Text.Of("Switch on") : Text.Of("Switch off");

    /// <summary>Lets an LED shine on the tree; null ends that.</summary>
    public void Select(int? led)
    {
        if (led == Selected) return;
        Selected = led;
        if (led is null) IsMoving = false;
        _sender.Send(() => led is { } number
            ? _tree.Controller.ShowTestAsync(TestPicture.Led, number, Lit)
            : _tree.Controller.ShowTestAsync(TestPicture.None));
    }

    [RelayCommand]
    private void Next() => Select(((Selected ?? -1) + 1) % Map.Count);

    [RelayCommand]
    private void Previous() => Select(((Selected ?? 0) + Map.Count - 1) % Map.Count);

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void Move() => IsMoving = !IsMoving;

    /// <summary>Takes over the new place of an LED.</summary>
    public void Place(LedPosition led)
    {
        _changed.Add(led.Index);
        Map = Map.With([led], NewId());
    }

    /// <summary>Puts the chosen LED where the string probably leads: between the two next to it.</summary>
    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void PutBetween()
    {
        int led = Selected!.Value;
        LedPosition? before = Neighbour(-1), after = Neighbour(1);
        if ((before ?? after) is not { } one) return;
        LedPosition other = before is null || after is null ? one : after.Value;
        Place(new LedPosition(led, (one.X + other.X) / 2, (one.Y + other.Y) / 2, (one.Z + other.Z) / 2, Map[led].Flags & LedFlags.Off | LedFlags.Interpolated, 40));

        LedPosition? Neighbour(int step)
        {
            int i = led + step;
            return i >= 0 && i < Map.Count && Map[i].Known ? Map[i] : null;
        }
    }

    /// <summary>For an LED that is broken or hangs somewhere else; pressed again, it is used once more.</summary>
    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void SwitchOff()
    {
        LedPosition p = Map[Selected!.Value];
        Place(new LedPosition(p.Index, p.X, p.Y, p.Z, p.Flags ^ LedFlags.Off, p.Quality));
    }

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Undo()
    {
        _changed.Clear();
        Map = _stored;
    }

    /// <summary>Stores the corrections in the controller.</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))]
    private Task SaveAsync() => TryAsync(async () =>
    {
        LedMap sent = Map;
        await _tree.Controller.SendMapAsync(sent);
        _stored = sent;
        _changed.Clear();
        OnPropertyChanged(nameof(HasChanges));
        SaveCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged();
        await _tree.RefreshAsync();
    });

    /// <summary>Lets the band of light climb the tree: it must rise evenly.</summary>
    [RelayCommand]
    private void ShowBand()
    {
        Selected = null;
        IsMoving = false;
        _sender.Send(() => _tree.Controller.ShowTestAsync(TestPicture.Band, seconds: (int)TestBand.Seconds));
    }

    private static uint NewId() => (uint)Random.Shared.NextInt64(1, 1L << 32);
}
