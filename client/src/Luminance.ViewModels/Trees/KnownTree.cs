namespace Luminance.ViewModels.Trees;

/// <summary>A tree the application remembers.</summary>
/// <param name="Id">Of its controller: stays the same when name and address change.</param>
/// <param name="Host">Its name in the network, without ".local".</param>
/// <param name="Address">Where it was reached the last time.</param>
public sealed record KnownTree(string Id, string Name, string Host, string Address)
{
    /// <summary>The address that stands for the simulated tree.</summary>
    public const string Demo = "demo";

    /// <summary>The address of every controller in its own network.</summary>
    public const string OwnAddress = "4.3.2.1";

    public bool IsDemo => Address == Demo;

    /// <summary>Whether the tree is used without home Wi-Fi.</summary>
    public bool IsAlone => Address == OwnAddress;
}

/// <summary>Keeps the trees when the application is closed.</summary>
public interface ITreeStore
{
    IReadOnlyList<KnownTree> Load();
    void Save(IReadOnlyList<KnownTree> trees);
}

/// <summary>A controller that has announced itself in the network.</summary>
/// <param name="Id">Null if it does not tell.</param>
public sealed record FoundController(string? Id, string Name, string Address);

/// <summary>What the operating system must do to reach a controller.</summary>
public interface INetwork
{
    /// <summary>Looks for controllers in the Wi-Fi the phone is in, until it is cancelled.</summary>
    IAsyncEnumerable<FoundController> SearchAsync(CancellationToken cancel);

    /// <summary>Whether <see cref="JoinOwnNetworkAsync"/> works on this phone.</summary>
    bool CanJoin { get; }

    /// <summary>
    /// Joins the network a controller opens itself. The operating system asks the user to agree.
    /// </summary>
    /// <param name="password">Null for the open network of the set-up.</param>
    /// <returns>Leads back to the former network when it is disposed of; null if the user or the phone said no.</returns>
    Task<IDisposable?> JoinOwnNetworkAsync(string? password, CancellationToken cancel);

    /// <summary>
    /// Sends everything through the Wi-Fi the phone is in, even if that leads nowhere else: otherwise a phone
    /// prefers its mobile network. For the own network of a controller, joined by hand.
    /// </summary>
    /// <returns>Ends that when it is disposed of; null if the phone is in no Wi-Fi.</returns>
    Task<IDisposable?> HoldWifiAsync(CancellationToken cancel);
}
