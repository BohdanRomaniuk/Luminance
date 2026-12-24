using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Channels;
using Android.Content;
using Android.Net;
using Android.Net.Nsd;
using Android.Net.Wifi;
using Android.OS;
using Luminance.ViewModels.Trees;

namespace Luminance.App;

/// <summary>Finds controllers in the Wi-Fi, and joins the network a new one opens.</summary>
internal sealed class AndroidNetwork(Context context) : INetwork
{
    private const string ServiceType = "_luminance._tcp", OwnNetworks = "Luminance-";
    private static readonly TimeSpan PatienceForUser = TimeSpan.FromMinutes(2), PatienceForWifi = TimeSpan.FromSeconds(3);

    private readonly ConnectivityManager _connections = (ConnectivityManager)context.GetSystemService(Context.ConnectivityService)!;
    private readonly NsdManager _services = (NsdManager)context.GetSystemService(Context.NsdService)!;

    // ---- the network of a new controller ----

    public bool CanJoin => OperatingSystem.IsAndroidVersionAtLeast(29);

    public async Task<IDisposable?> JoinOwnNetworkAsync(string? password, CancellationToken cancel)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29)) return null;
        WifiNetworkSpecifier.Builder network = new WifiNetworkSpecifier.Builder().SetSsidPattern(new PatternMatcher(OwnNetworks, Pattern.Prefix));
        try
        {
            if (password is not null) network.SetWpa2Passphrase(password);
        }
        catch (Java.Lang.IllegalArgumentException)
        {
            return null;    // too short or with letters that no such password has
        }
        var link = new WifiLink(_connections);
        // Android shows a window with the networks it has found and asks for the user's consent.
        _connections.RequestNetwork(WithoutInternet().SetNetworkSpecifier(network.Build())!.Build()!, link);
        return await link.OpenAsync(PatienceForUser, cancel);
    }

    public async Task<IDisposable?> HoldWifiAsync(CancellationToken cancel)
    {
        var link = new WifiLink(_connections);
        _connections.RegisterNetworkCallback(WithoutInternet().Build()!, link);
        return await link.OpenAsync(PatienceForWifi, cancel);
    }

    private static NetworkRequest.Builder WithoutInternet() =>
        new NetworkRequest.Builder().AddTransportType(TransportType.Wifi)!.RemoveCapability(NetCapability.Internet)!;

    /// <summary>
    /// Sends everything this application sends through a certain Wi-Fi until it is disposed of. When one page follows
    /// another, two of them exist for a moment.
    /// </summary>
    private sealed class WifiLink(ConnectivityManager connections) : ConnectivityManager.NetworkCallback
    {
        private static readonly List<WifiLink> Open = [];

        private readonly TaskCompletionSource<bool> _joined = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Network? _network;
        private int _closed;

        public async Task<IDisposable?> OpenAsync(TimeSpan patience, CancellationToken cancel)
        {
            try
            {
                if (await _joined.Task.WaitAsync(patience, cancel)) return new Closer(this);
            }
            catch (Exception e) when (e is TimeoutException or System.OperationCanceledException)
            {
            }
            Close();
            return null;
        }

        public override void OnAvailable(Network network)
        {
            if (_closed != 0) return;
            Use(network);
            _joined.TrySetResult(true);
        }

        public override void OnUnavailable() => _joined.TrySetResult(false);

        public override void OnLost(Network network) => Use(null);

        private void Use(Network? network)
        {
            lock (Open)
            {
                _network = network;
                Open.Remove(this);
                if (network is not null) Open.Add(this);
                connections.BindProcessToNetwork(Open.Count > 0 ? Open[^1]._network : null);
            }
        }

        private void Close()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            Use(null);
            connections.UnregisterNetworkCallback(this);    // Android goes back to the former network
        }

        private sealed class Closer(WifiLink link) : IDisposable
        {
            public void Dispose() => link.Close();
        }
    }

    // ---- controllers that announce themselves ----

    public async IAsyncEnumerable<FoundController> SearchAsync([EnumeratorCancellation] CancellationToken cancel)
    {
        var found = Channel.CreateUnbounded<FoundController>();
        var listener = new Listener(_services, context, found.Writer);
        _services.DiscoverServices(ServiceType, NsdProtocol.DnsSd, listener);
        try
        {
            await foreach (FoundController controller in found.Reader.ReadAllAsync(cancel)) yield return controller;
        }
        finally
        {
            listener.Stop();
        }
    }

    private sealed class Listener(NsdManager services, Context context, ChannelWriter<FoundController> found) : Java.Lang.Object, NsdManager.IDiscoveryListener
    {
        private readonly Queue<NsdServiceInfo> _waiting = [];
        private bool _asking, _failed;

        public void Stop()
        {
            if (!_failed) services.StopServiceDiscovery(this);
        }

        public void OnServiceFound(NsdServiceInfo? service)
        {
            if (service is null) return;
            if (OperatingSystem.IsAndroidVersionAtLeast(34))
            {
                services.RegisterServiceInfoCallback(service, context.MainExecutor!, new Updates(services, found));
                return;
            }
            // Older versions answer only one question at a time.
            lock (_waiting) _waiting.Enqueue(service);
            AskNext(answered: false);
        }

        private void AskNext(bool answered)
        {
            NsdServiceInfo? next;
            lock (_waiting)
            {
                if (answered) _asking = false;
                if (_asking || !_waiting.TryDequeue(out next)) return;
                _asking = true;
            }
#pragma warning disable CA1422 // the way of the older versions
            services.ResolveService(next, new Answer(this, found));
#pragma warning restore CA1422
        }

        public void OnServiceLost(NsdServiceInfo? service)
        {
        }

        public void OnDiscoveryStarted(string? serviceType)
        {
        }

        public void OnDiscoveryStopped(string? serviceType) => found.TryComplete();

        public void OnStartDiscoveryFailed(string? serviceType, NsdFailure errorCode)
        {
            _failed = true;
            found.TryComplete();    // without a search there is still the way by the address
        }

        public void OnStopDiscoveryFailed(string? serviceType, NsdFailure errorCode)
        {
        }

        private sealed class Answer(Listener listener, ChannelWriter<FoundController> found) : Java.Lang.Object, NsdManager.IResolveListener
        {
            public void OnServiceResolved(NsdServiceInfo? service)
            {
                Report(service, found);
                listener.AskNext(answered: true);
            }

            public void OnResolveFailed(NsdServiceInfo? service, NsdFailure errorCode) => listener.AskNext(answered: true);
        }
    }

    [SupportedOSPlatform("android34.0")]
    private sealed class Updates(NsdManager services, ChannelWriter<FoundController> found) : Java.Lang.Object, NsdManager.IServiceInfoCallback
    {
        public void OnServiceUpdated(NsdServiceInfo service)
        {
            if (Report(service, found)) services.UnregisterServiceInfoCallback(this);
        }

        public void OnServiceInfoCallbackRegistrationFailed(NsdFailure errorCode)
        {
        }

        public void OnServiceInfoCallbackUnregistered()
        {
        }

        public void OnServiceLost()
        {
        }
    }

    private static bool Report(NsdServiceInfo? service, ChannelWriter<FoundController> found)
    {
        if (service is null) return false;
#pragma warning disable CA1422 // the way of the older versions
        Java.Net.InetAddress? place = OperatingSystem.IsAndroidVersionAtLeast(34) ? service.HostAddresses.FirstOrDefault(a => a.GetAddress() is { Length: 4 }) : service.Host;
#pragma warning restore CA1422
        if (place?.HostAddress is not { } address) return false;
        string? id = service.Attributes is { } texts && texts.TryGetValue("id", out byte[]? bytes) && bytes is not null ? Encoding.ASCII.GetString(bytes) : null;
        found.TryWrite(new FoundController(id, service.ServiceName ?? address, service.Port is 80 or 0 ? address : $"{address}:{service.Port}"));
        return true;
    }
}

/// <summary>From Android 17 on an application must ask before it may speak to devices in the home network.</summary>
internal sealed class LocalNetworkPermission : Permissions.BasePlatformPermission
{
    public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
        OperatingSystem.IsAndroidVersionAtLeast(37) ? [("android.permission.ACCESS_LOCAL_NETWORK", true)] : [];
}
