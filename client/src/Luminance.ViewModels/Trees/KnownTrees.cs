using Luminance.Device;
using Luminance.Device.Demo;

namespace Luminance.ViewModels.Trees;

/// <summary>The remembered trees, and the connections to them.</summary>
public sealed class KnownTrees(ITreeStore store, INetwork network, Func<string, IController>? open = null)
{
    private static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(8);

    private readonly List<KnownTree> _trees = [.. store.Load()];
    private readonly Func<string, IController> _open = open ?? (address => new HttpController(address));
    private IController? _demo;

    public IReadOnlyList<KnownTree> All => _trees;
    public INetwork Network => network;

    /// <summary>Opens a connection. The one to the simulated tree stays the same as long as the application runs.</summary>
    public IController Open(string address) => address == KnownTree.Demo ? _demo ??= new DemoController() : _open(address);

    /// <summary>Remembers a tree, or what has changed about it.</summary>
    public KnownTree Remember(ControllerStatus status, string address)
    {
        var tree = new KnownTree(status.Id, status.Name, status.Host, address);
        int at = _trees.FindIndex(t => t.Id == tree.Id);
        if (at >= 0 && _trees[at] == tree) return tree;
        if (at >= 0) _trees[at] = tree;
        else _trees.Add(tree);
        store.Save(_trees);
        return tree;
    }

    public void Forget(KnownTree tree)
    {
        if (_trees.RemoveAll(t => t.Id == tree.Id) > 0) store.Save(_trees);
    }

    /// <summary>
    /// Looks for a tree that is no longer where it was: the router may have given it another address.
    /// </summary>
    public async Task<KnownTree?> FindAgainAsync(KnownTree tree, CancellationToken cancel = default)
    {
        if (tree.IsDemo) return tree;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(SearchTime);
        try
        {
            await foreach (FoundController found in network.SearchAsync(limit.Token))
            {
                if (found.Id is not null && found.Id != tree.Id) continue;
                using IController controller = Open(found.Address);
                try
                {
                    ControllerStatus status = await controller.GetStatusAsync(limit.Token);
                    if (status.Id == tree.Id) return Remember(status, found.Address);
                }
                catch (ControllerException)
                {
                    // Not this one.
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
        }
        return null;
    }
}
