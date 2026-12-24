using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Core.Effects;
using Luminance.Device;

namespace Luminance.ViewModels.Trees;

/// <summary>A tree in the list.</summary>
public sealed partial class TreeCard(KnownTree tree) : ObservableObject
{
    public KnownTree Tree { get; internal set; } = tree;

    [ObservableProperty]
    public partial string Name { get; internal set; } = tree.Name;

    [ObservableProperty]
    public partial string State { get; internal set; } = "";

    [ObservableProperty]
    public partial bool IsOnline { get; internal set; }

    [ObservableProperty]
    public partial bool IsOn { get; internal set; }
}

/// <summary>The first page: all trees the application knows.</summary>
public sealed partial class TreesViewModel(KnownTrees trees) : PageViewModel
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(4);

    public ObservableCollection<TreeCard> Cards { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    public TreeViewModel Open(TreeCard card) => new(card.Tree, trees);

    /// <summary>Keeps the list up to date until it is cancelled.</summary>
    public async Task WatchAsync(CancellationToken cancel)
    {
        using IDisposable? wifi = trees.All.Any(t => t.IsAlone) ? await trees.Network.HoldWifiAsync(cancel) : null;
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

    public async Task RefreshAsync(CancellationToken cancel = default)
    {
        for (int i = Cards.Count - 1; i >= 0; --i)
        {
            if (trees.All.All(t => t.Id != Cards[i].Tree.Id)) Cards.RemoveAt(i);
        }
        foreach (KnownTree tree in trees.All)
        {
            if (Cards.FirstOrDefault(c => c.Tree.Id == tree.Id) is { } card) card.Tree = tree;
            else Cards.Add(new TreeCard(tree));
        }
        IsEmpty = Cards.Count == 0;
        await Task.WhenAll(Cards.ToList().Select(card => RefreshAsync(card, cancel)));
    }

    private async Task RefreshAsync(TreeCard card, CancellationToken cancel)
    {
        using IController controller = trees.Open(card.Tree.Address);
        try
        {
            Follow(card, await controller.GetStatusAsync(cancel));
        }
        catch (ControllerException)
        {
            card.IsOnline = false;
            card.State = Text.Of("No answer");
        }
    }

    private void Follow(TreeCard card, ControllerStatus status)
    {
        card.Tree = trees.Remember(status, card.Tree.Address);
        card.Name = status.Name;
        card.IsOn = status.On;
        card.IsOnline = true;
        card.State = status.On ? Text.Of(Effect.ByKey(status.Effect)?.Name ?? status.Effect) : Text.Of("Off");
    }

    /// <summary>Switches a tree on or off.</summary>
    [RelayCommand]
    private Task SwitchAsync(TreeCard card) => TryAsync(async () =>
    {
        using IController controller = trees.Open(card.Tree.Address);
        await controller.ChangeSettingsAsync(new Dictionary<string, string> { ["on"] = card.IsOn ? "0" : "1" });
        Follow(card, await controller.GetStatusAsync());
    });

    /// <summary>Takes a tree out of the list. Its controller stays as it is.</summary>
    [RelayCommand]
    private void Forget(TreeCard card)
    {
        trees.Forget(card.Tree);
        Cards.Remove(card);
        IsEmpty = Cards.Count == 0;
    }
}
