using System.Runtime.CompilerServices;
using Luminance.Core.Films;
using Luminance.Core.Mapping;
using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Tests;

internal sealed class MemoryStore(params KnownTree[] trees) : ITreeStore
{
    public IReadOnlyList<KnownTree> Trees { get; private set; } = trees;
    public IReadOnlyList<KnownTree> Load() => Trees;
    public void Save(IReadOnlyList<KnownTree> trees) => Trees = [.. trees];
}

internal sealed class FakeNetwork : INetwork, IDisposable
{
    public List<FoundController> Announced { get; } = [];
    public bool Agrees { get; set; } = true;

    /// <summary>Whether the phone is in the network of the controller.</summary>
    public bool InOwnNetwork { get; private set; }
    public string? PasswordUsed { get; private set; }
    public bool CanJoin => true;

    public async IAsyncEnumerable<FoundController> SearchAsync([EnumeratorCancellation] CancellationToken cancel)
    {
        foreach (FoundController found in Announced.ToArray())
        {
            await Task.Yield();
            yield return found;
        }
        await Task.Delay(Timeout.Infinite, cancel);
    }

    public Task<IDisposable?> JoinOwnNetworkAsync(string? password, CancellationToken cancel)
    {
        (InOwnNetwork, PasswordUsed) = (Agrees, password);
        return Task.FromResult<IDisposable?>(Agrees ? this : null);
    }

    public Task<IDisposable?> HoldWifiAsync(CancellationToken cancel) => JoinOwnNetworkAsync(null, cancel);

    public void Dispose() => InOwnNetwork = false;
}

/// <summary>
/// The demo controller behind a connection that can fail, and that writes down what is sent through it.
/// </summary>
internal sealed class Wire(DemoController inner, string address = "192.168.1.50", string id = "a1b2c3d4e5f6") : IController
{
    public bool IsCut { get; set; }
    public TimeSpan Slowness { get; set; }
    public WifiState? Wifi { get; set; }

    /// <summary>Happens once, while the next answer with settings or effects is on its way.</summary>
    public Func<Task>? Meanwhile { get; set; }
    public List<IReadOnlyDictionary<string, string>> Settings { get; } = [];
    public List<EffectChoice> Effects { get; } = [];
    public List<(TestPicture Picture, int Led)> Tests { get; } = [];
    public List<(string Name, string Password)> Joins { get; } = [];
    public List<Film> Drawings { get; } = [];

    /// <summary>Requests for films: "list", "get 3", "put 3", "delete 3".</summary>
    public List<string> Films { get; } = [];
    public string Address => address;

    private async Task<T> Through<T>(Func<Task<T>> request)
    {
        if (Slowness > TimeSpan.Zero) await Task.Delay(Slowness);
        if (IsCut || IsClosed) throw new ControllerException(ControllerProblem.NoAnswer, "Cut.");
        return await request();
    }

    private async Task<T> Delayed<T>(Task<T> request)
    {
        T answer = await request;
        if (Meanwhile is { } meanwhile)
        {
            Meanwhile = null;
            await meanwhile();
        }
        return answer;
    }

    private Task Through(Func<Task> request) => Through(async () => { await request(); return true; });

    public Task<ControllerStatus> GetStatusAsync(CancellationToken cancel = default) => Through(async () =>
    {
        ControllerStatus status = await inner.GetStatusAsync(cancel);
        return status with { Id = id, Wifi = Wifi ?? status.Wifi };
    });

    public Task<ControllerSettings> GetSettingsAsync(CancellationToken cancel = default) => Through(() => inner.GetSettingsAsync(cancel));

    public Task<ControllerSettings> ChangeSettingsAsync(IReadOnlyDictionary<string, string> changes, CancellationToken cancel = default) => Through(() =>
    {
        Settings.Add(changes);
        return Delayed(inner.ChangeSettingsAsync(changes, cancel));
    });

    public Task<EffectCatalogue> GetEffectsAsync(CancellationToken cancel = default) => Through(() => Delayed(inner.GetEffectsAsync(cancel)));

    public Task<int> ShowEffectAsync(EffectChoice choice, CancellationToken cancel = default) => Through(() =>
    {
        Effects.Add(choice);
        return inner.ShowEffectAsync(choice, cancel);
    });

    public Task ShowTestAsync(TestPicture picture, int led = 0, int seconds = 10, CancellationToken cancel = default) => Through(() =>
    {
        Tests.Add((picture, led));
        return inner.ShowTestAsync(picture, led, seconds, cancel);
    });

    public Task<LedMap?> GetMapAsync(CancellationToken cancel = default) => Through(() => inner.GetMapAsync(cancel));
    public Task SendMapAsync(LedMap map, CancellationToken cancel = default) => Through(() => inner.SendMapAsync(map, cancel));

    public Task<FilmList> GetFilmsAsync(CancellationToken cancel = default) => Through(() =>
    {
        Films.Add("list");
        return Delayed(inner.GetFilmsAsync(cancel));
    });

    public Task<Film?> GetFilmAsync(int slot, CancellationToken cancel = default) => Through(() =>
    {
        Films.Add($"get {slot}");
        return inner.GetFilmAsync(slot, cancel);
    });

    public Task SendFilmAsync(int slot, Film film, CancellationToken cancel = default) => Through(() =>
    {
        Films.Add($"put {slot}");
        return inner.SendFilmAsync(slot, film, cancel);
    });

    public Task DeleteFilmAsync(int slot, CancellationToken cancel = default) => Through(() =>
    {
        Films.Add($"delete {slot}");
        return inner.DeleteFilmAsync(slot, cancel);
    });

    public Task ShowDrawingAsync(Film film, int seconds = 60, CancellationToken cancel = default) => Through(() =>
    {
        Drawings.Add(film);
        return inner.ShowDrawingAsync(film, seconds, cancel);
    });

    public Task<byte[]> GetLiveAsync(CancellationToken cancel = default) => Through(() => inner.GetLiveAsync(cancel));
    public Task<NetworkList> GetNetworksAsync(bool search = false, CancellationToken cancel = default) => Through(() => inner.GetNetworksAsync(search, cancel));
    public Task<WifiState> GetWifiAsync(CancellationToken cancel = default) => Through(async () => Wifi ?? await inner.GetWifiAsync(cancel));

    public Task JoinWifiAsync(string name, string password, CancellationToken cancel = default) => Through(() =>
    {
        Joins.Add((name, password));
        return Task.CompletedTask;
    });

    public Task SetClockAsync(DateTimeOffset now, CancellationToken cancel = default) => Through(() => inner.SetClockAsync(now, cancel));
    public Task ResetAsync(ResetTarget what, CancellationToken cancel = default) => Through(() => inner.ResetAsync(what, cancel));
    public Task RestartAsync(CancellationToken cancel = default) => Through(() => inner.RestartAsync(cancel));
    public Task<IScanLink> StartScanAsync(CancellationToken cancel = default) => Through(() => inner.StartScanAsync(cancel));

    /// <summary>The object stands for all connections to this address; the last one that was opened counts.</summary>
    public Wire Open()
    {
        IsClosed = false;
        return this;
    }

    public bool IsClosed { get; private set; }
    public void Dispose() => IsClosed = true;
}
