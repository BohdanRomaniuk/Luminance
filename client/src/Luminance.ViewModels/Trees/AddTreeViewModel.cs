using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Device;

namespace Luminance.ViewModels.Trees;

/// <summary>The page for adding a tree: a new controller, one in the Wi-Fi, by its address, or the demonstration.</summary>
public sealed partial class AddTreeViewModel(KnownTrees trees) : PageViewModel
{
    /// <summary>A tree is in the list now.</summary>
    public event Action<KnownTree>? Added;

    /// <summary>The phone is in the own network of a new controller.</summary>
    public event Action<SetupViewModel>? Joined;

    /// <summary>Controllers that have announced themselves.</summary>
    public ObservableCollection<FoundController> Found { get; } = [];

    [ObservableProperty]
    public partial bool IsSearching { get; private set; }

    /// <summary>Typed in by hand.</summary>
    [ObservableProperty]
    public partial string Address { get; set; } = "";

    /// <summary>Of the own network of a controller that asks for one.</summary>
    [ObservableProperty]
    public partial string OwnPassword { get; set; } = "";

    public bool CanJoin => trees.Network.CanJoin;

    /// <summary>Looks for controllers in the Wi-Fi of the phone as long as the page is visible.</summary>
    public async Task SearchAsync(CancellationToken cancel)
    {
        IsSearching = true;
        try
        {
            await foreach (FoundController found in trees.Network.SearchAsync(cancel))
            {
                if (Found.All(f => f.Address != found.Address)) Found.Add(found);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsSearching = false;
        }
    }

    [RelayCommand]
    private Task AddFoundAsync(FoundController found) => AddAsync(found.Address);

    [RelayCommand]
    private Task AddByAddressAsync()
    {
        if (HttpController.AddressFrom(Address) is { } address) return AddAsync(address);
        Problem = Text.Of("This is no address. It looks like 192.168.1.50 and is shown in the list of devices of the router.");
        return Task.CompletedTask;
    }

    [RelayCommand]
    private Task AddDemoAsync() => AddAsync(KnownTree.Demo);

    private Task AddAsync(string address) => TryAsync(async () =>
    {
        using IController controller = trees.Open(address);
        KnownTree tree = trees.Remember(await controller.GetStatusAsync(), address);
        Added?.Invoke(tree);
    });

    /// <summary>Joins the network of a new controller.</summary>
    [RelayCommand]
    private Task JoinAsync(CancellationToken cancel) => TryAsync(async () =>
    {
        IDisposable? network = await trees.Network.JoinOwnNetworkAsync(OwnPassword.Trim() is { Length: > 0 } password ? password : null, cancel);
        if (network is null) Problem = Text.Of("The phone has not joined the network of the controller. Is it plugged in? Its network opens some seconds later.");
        else Joined?.Invoke(new SetupViewModel(trees, KnownTree.OwnAddress, network));
    });

    /// <summary>The user has joined the network of the controller in the settings of the phone.</summary>
    [RelayCommand]
    private Task ContinueAsync(CancellationToken cancel) => TryAsync(async () =>
    {
        IDisposable? network = await trees.Network.HoldWifiAsync(cancel);
        try
        {
            using IController controller = trees.Open(KnownTree.OwnAddress);
            await controller.GetStatusAsync(cancel);
        }
        catch (ControllerException)
        {
            network?.Dispose();
            Problem = Text.Of("This phone is not in the network of a controller. Its name begins with “Luminance-”.");
            return;
        }
        Joined?.Invoke(new SetupViewModel(trees, KnownTree.OwnAddress, network));
    });
}
