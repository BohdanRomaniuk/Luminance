using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Luminance.Device;

namespace Luminance.ViewModels.Trees;

/// <summary>The page that brings a controller into the home Wi-Fi.</summary>
/// <param name="address">Where the controller is reached now.</param>
/// <param name="ownNetwork">Holds the phone in the network of the controller; null if it is in the home Wi-Fi already.</param>
public sealed partial class SetupViewModel(KnownTrees trees, string address, IDisposable? ownNetwork) : PageViewModel, IDisposable
{
    private static readonly TimeSpan LongestAttempt = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LongestReturn = TimeSpan.FromSeconds(30);

    private readonly IController _controller = trees.Open(address);
    private readonly TimeProvider _time = TimeProvider.System;
    private IDisposable? _ownNetwork = ownNetwork;
    private string? _homeAddress;

    /// <summary>The controller is in the home Wi-Fi, and the phone reaches it there.</summary>
    public event Action<KnownTree>? Finished;

    [ObservableProperty]
    public partial IReadOnlyList<WifiNetwork> Networks { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsSearching { get; private set; }

    /// <summary>The name of the home network: chosen from the list or typed in.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial string Network { get; set; } = "";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    /// <summary>What happens at the moment.</summary>
    [ObservableProperty]
    public partial string? Progress { get; private set; }

    /// <summary>
    /// The controller has joined the home Wi-Fi, but the phone does not reach it there: it is probably in another network.
    /// </summary>
    [ObservableProperty]
    public partial bool IsWaitingForPhone { get; private set; }

    /// <summary>The password of the controller's own network, for using it without home Wi-Fi.</summary>
    [ObservableProperty]
    public partial WifiState? OwnNetwork { get; private set; }

    [RelayCommand]
    private async Task SearchAsync(CancellationToken cancel)
    {
        Problem = null;
        IsSearching = true;
        try
        {
            OwnNetwork ??= await _controller.GetWifiAsync(cancel);
            NetworkList list = await _controller.GetNetworksAsync(search: true, cancel);
            for (int i = 0; i < 20 && list.Searching; ++i)
            {
                await Task.Delay(700, cancel);
                list = await _controller.GetNetworksAsync(cancel: cancel);
            }
            Networks = [.. list.Networks.OrderByDescending(n => n.Rssi)];
        }
        catch (ControllerException e)
        {
            Problem = Explain(e);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsSearching = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasNetwork))]
    private Task ConnectAsync() => TryAsync(async () =>
    {
        Progress = Text.Of("The controller joins {0}…", Network);
        try
        {
            // The first time the clock of the tree gets the time zone of the phone as well.
            await _controller.ChangeSettingsAsync(new Dictionary<string, string> { ["timeZone"] = TimeZoneRule.For(TimeZoneInfo.Local, DateTime.Now.Year) });
            await _controller.JoinWifiAsync(Network, Password);
            WifiState wifi = await OutcomeAsync();
            if (wifi.Attempt != JoinState.Connected)
            {
                Problem = Explain(wifi.Attempt);
                return;
            }
            _homeAddress = wifi.Ip;
            await FinishAsync();
        }
        finally
        {
            Progress = null;
        }
    });

    private bool HasNetwork => Network.Trim().Length > 0;

    private async Task<WifiState> OutcomeAsync()
    {
        long start = _time.GetTimestamp();
        while (true)
        {
            await Task.Delay(1000);
            try
            {
                WifiState wifi = await _controller.GetWifiAsync();
                if (wifi.Attempt is not (JoinState.Connecting or JoinState.Idle)) return wifi;
                if (_time.GetElapsedTime(start) > LongestAttempt) return wifi with { Attempt = JoinState.Failed };
            }
            catch (ControllerException e) when (e.Problem == ControllerProblem.NoAnswer && _time.GetElapsedTime(start) < LongestAttempt)
            {
                // Its own network moves to the channel of the home network, and the phone loses it for a moment.
            }
        }
    }

    /// <summary>Goes back to the home Wi-Fi and looks for the controller there.</summary>
    [RelayCommand]
    private Task FinishAsync() => TryAsync(async () =>
    {
        Progress = Text.Of("The controller is in the Wi-Fi. Looking for it there…");
        IsWaitingForPhone = false;
        _ownNetwork?.Dispose();
        _ownNetwork = null;
        try
        {
            long start = _time.GetTimestamp();
            using IController home = trees.Open(_homeAddress ?? address);
            while (true)
            {
                try
                {
                    ControllerStatus status = await home.GetStatusAsync();
                    KnownTree tree = trees.Remember(status, home.Address);
                    Finished?.Invoke(tree);
                    return;
                }
                catch (ControllerException) when (_time.GetElapsedTime(start) < LongestReturn)
                {
                    await Task.Delay(1000);
                }
                catch (ControllerException)
                {
                    IsWaitingForPhone = true;
                    Problem = Text.Of("The controller is in your Wi-Fi, but this phone does not reach it. Connect the phone to the network {0} and try again.", Network);
                    return;
                }
            }
        }
        finally
        {
            Progress = null;
        }
    });

    /// <summary>
    /// The tree is used without home Wi-Fi. Its own network stays, from now on with the password in <see cref="OwnNetwork"/>,
    /// and the phone has to join it once more.
    /// </summary>
    [ObservableProperty]
    public partial bool IsAlone { get; private set; }

    [RelayCommand]
    private Task UseAloneAsync() => TryAsync(async () =>
    {
        OwnNetwork ??= await _controller.GetWifiAsync();
        await _controller.SetClockAsync(DateTimeOffset.UtcNow);
        await _controller.ChangeSettingsAsync(new Dictionary<string, string>
        {
            ["alone"] = "1", ["timeZone"] = TimeZoneRule.For(TimeZoneInfo.Local, DateTime.Now.Year),
        });
        _ownNetwork?.Dispose();
        _ownNetwork = null;
        IsAlone = true;
    });

    /// <summary>The user has joined the protected network in the settings of the phone.</summary>
    [RelayCommand]
    private Task FinishAloneAsync(CancellationToken cancel) => TryAsync(async () =>
    {
        using IDisposable? wifi = await trees.Network.HoldWifiAsync(cancel);
        try
        {
            using IController controller = trees.Open(KnownTree.OwnAddress);
            KnownTree tree = trees.Remember(await controller.GetStatusAsync(cancel), KnownTree.OwnAddress);
            Finished?.Invoke(tree);
        }
        catch (ControllerException)
        {
            Problem = Text.Of("This phone is not in the network of the tree yet: {0}.", OwnNetwork?.OwnName ?? "Luminance-…");
        }
    });

    private static string Explain(JoinState attempt) => attempt switch
    {
        JoinState.WrongPassword => Text.Of("The password was not right."),
        JoinState.NotFound => Text.Of("This network was not found. Is the name right, and is it a 2.4 GHz network?"),
        JoinState.NoAddress => Text.Of("The router gave no address. Try once more, or restart the router."),
        _ => Text.Of("The router refused the connection."),
    };

    public void Dispose()
    {
        _ownNetwork?.Dispose();
        _controller.Dispose();
    }
}
