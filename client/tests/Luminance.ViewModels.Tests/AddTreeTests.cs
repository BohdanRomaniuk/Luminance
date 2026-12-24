using Luminance.Device;
using Luminance.Device.Demo;
using Luminance.ViewModels.Trees;

namespace Luminance.ViewModels.Tests;

public sealed class AddTreeTests
{
    private readonly MemoryStore _store = new();
    private readonly FakeNetwork _network = new();
    private readonly Wire _wire = new(new DemoController(50)) { Wifi = Idle };
    private readonly Dictionary<string, IController> _reachable = [];
    private readonly KnownTrees _trees;
    private readonly AddTreeViewModel _page;

    private static WifiState Idle => new() { Own = OwnNetwork.Open, OwnName = "Luminance-E5F6", OwnPassword = "abcdefgh23" };

    public AddTreeTests()
    {
        _trees = new KnownTrees(_store, _network, address => _reachable.TryGetValue(address, out IController? c) ? c : new Wire(new DemoController(1), address) { IsCut = true });
        _page = new AddTreeViewModel(_trees);
    }

    [Fact]
    public async Task A_new_controller_is_brought_into_the_home_network()
    {
        _reachable[KnownTree.OwnAddress] = _wire;
        SetupViewModel? setup = null;
        _page.Joined += s => setup = s;
        await _page.JoinCommand.ExecuteAsync(null);
        Assert.True(_network.InOwnNetwork);
        Assert.Null(_network.PasswordUsed);

        await setup!.SearchCommand.ExecuteAsync(null);
        Assert.Equal(["Home", "Neighbours", "Café"], setup.Networks.Select(n => n.Name));
        Assert.False(setup.ConnectCommand.CanExecute(null));
        setup.Network = "Home";
        setup.Password = "wrong";
        _wire.Wifi = Idle with { Attempt = JoinState.WrongPassword };
        await setup.ConnectCommand.ExecuteAsync(null);
        Assert.Equal("The password was not right.", setup.Problem);
        Assert.True(_network.InOwnNetwork);

        KnownTree? finished = null;
        setup.Finished += t => finished = t;
        setup.Password = "right";
        _wire.Wifi = Idle with { State = JoinState.Connected, Attempt = JoinState.Connected, Name = "Home", Ip = "192.168.1.50" };
        _reachable["192.168.1.50"] = _wire;
        await setup.ConnectCommand.ExecuteAsync(null);
        Assert.Equal([("Home", "wrong"), ("Home", "right")], _wire.Joins);
        Assert.False(_network.InOwnNetwork);
        Assert.Equal("192.168.1.50", finished?.Address);
        Assert.Equal(finished, Assert.Single(_store.Trees));
        Assert.Null(setup.Problem);
        // The clock got its time zone.
        Assert.Contains(_wire.Settings, s => s.ContainsKey("timeZone"));
    }

    [Fact]
    public async Task Without_a_home_network_the_tree_keeps_its_own()
    {
        _reachable[KnownTree.OwnAddress] = _wire;
        SetupViewModel? setup = null;
        _page.Joined += s => setup = s;
        await _page.JoinCommand.ExecuteAsync(null);
        await setup!.SearchCommand.ExecuteAsync(null);
        Assert.Equal("abcdefgh23", setup.OwnNetwork?.OwnPassword);
        KnownTree? finished = null;
        setup.Finished += t => finished = t;
        await setup.UseAloneCommand.ExecuteAsync(null);
        Assert.Contains(_wire.Settings, s => s.GetValueOrDefault("alone") == "1");
        // Its network opens again, now with a password, so the phone has lost it.
        Assert.Equal((true, false, null), (setup.IsAlone, _network.InOwnNetwork, finished));

        _reachable.Remove(KnownTree.OwnAddress);
        await setup.FinishAloneCommand.ExecuteAsync(null);
        Assert.StartsWith("This phone is not in the network of the tree yet: Luminance-", setup.Problem);
        Assert.Null(finished);

        _reachable[KnownTree.OwnAddress] = _wire;
        await setup.FinishAloneCommand.ExecuteAsync(null);
        Assert.Equal((KnownTree.OwnAddress, true), (finished?.Address, finished?.IsAlone));
    }

    [Fact]
    public async Task Pages_of_a_tree_without_home_network_keep_the_phone_in_its_own()
    {
        _reachable[KnownTree.OwnAddress] = _wire;
        using var tree = new TreeViewModel(new KnownTree("a1b2c3d4e5f6", "Tree", "h", KnownTree.OwnAddress), _trees);
        using var visible = new CancellationTokenSource();
        Task watching = tree.WatchAsync(visible.Token);
        Assert.True(_network.InOwnNetwork);
        await visible.CancelAsync();
        await watching;
        Assert.False(_network.InOwnNetwork);
    }

    [Fact]
    public async Task A_phone_that_does_not_join_is_told_why()
    {
        _network.Agrees = false;
        await _page.JoinCommand.ExecuteAsync(null);
        Assert.StartsWith("The phone has not joined", _page.Problem);
    }

    [Fact]
    public async Task The_own_network_can_be_joined_by_hand()
    {
        bool joined = false;
        _page.Joined += _ => joined = true;
        await _page.ContinueCommand.ExecuteAsync(null);
        Assert.StartsWith("This phone is not in the network of a controller", _page.Problem);
        Assert.False(joined || _network.InOwnNetwork);
        _reachable[KnownTree.OwnAddress] = _wire;
        await _page.ContinueCommand.ExecuteAsync(null);
        Assert.True(joined && _network.InOwnNetwork);
    }

    [Fact]
    public async Task Controllers_in_the_network_are_listed_once_and_can_be_added()
    {
        _network.Announced.Add(new FoundController("a1b2c3d4e5f6", "Tree", "192.168.1.50"));
        _network.Announced.Add(new FoundController("a1b2c3d4e5f6", "Tree", "192.168.1.50"));
        using var cancel = new CancellationTokenSource(200);
        await _page.SearchAsync(cancel.Token);
        FoundController found = Assert.Single(_page.Found);

        _reachable["192.168.1.50"] = _wire;
        KnownTree? added = null;
        _page.Added += t => added = t;
        await _page.AddFoundCommand.ExecuteAsync(found);
        Assert.Equal("a1b2c3d4e5f6", added?.Id);
    }

    [Theory]
    [InlineData("nonsense address", "This is no address")]
    [InlineData("192.168.1.99", "The controller does not answer")]
    public async Task A_wrong_address_is_explained(string address, string expected)
    {
        _page.Address = address;
        await _page.AddByAddressCommand.ExecuteAsync(null);
        Assert.StartsWith(expected, _page.Problem);
        Assert.Empty(_store.Trees);
    }

    [Fact]
    public async Task The_demonstration_is_a_tree_like_the_others()
    {
        KnownTree? added = null;
        _page.Added += t => added = t;
        await _page.AddDemoCommand.ExecuteAsync(null);
        Assert.True(added?.IsDemo);

        var list = new TreesViewModel(_trees);
        await list.RefreshAsync();
        TreeCard card = Assert.Single(list.Cards);
        Assert.Equal((true, true, "Candy cane"), (card.IsOnline, card.IsOn, card.State));
        await list.SwitchCommand.ExecuteAsync(card);
        Assert.Equal((false, "Off"), (card.IsOn, card.State));
        // The page of the tree speaks with the same simulated controller.
        using TreeViewModel tree = list.Open(card);
        await tree.RefreshAsync();
        Assert.False(tree.IsOn);

        list.ForgetCommand.Execute(card);
        Assert.True(list.IsEmpty);
        Assert.Empty(_store.Trees);
    }

    [Fact]
    public async Task A_tree_that_does_not_answer_stays_in_the_list()
    {
        var store = new MemoryStore(new KnownTree("x", "Away", "h", "192.168.1.99"));
        var list = new TreesViewModel(new KnownTrees(store, _network, a => new Wire(new DemoController(1), a) { IsCut = true }));
        await list.RefreshAsync();
        TreeCard card = Assert.Single(list.Cards);
        Assert.Equal((false, "Away", "No answer"), (card.IsOnline, card.Name, card.State));
    }
}
