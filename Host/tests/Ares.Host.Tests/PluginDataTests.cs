using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Plugins;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

/// <summary>What plugins do with a raid's result and what they keep in Host's database.</summary>
public sealed class PluginDataTests : IDisposable
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();
    private readonly StringWriter _log = new();

    public void Dispose()
    {
        _log.Dispose();
        _database.Dispose();
    }

    [Theory]
    [InlineData("throws", "on purpose")]
    [InlineData("null", "null")]
    [InlineData("invalid", "Experience must be")]
    [InlineData("too large", "too large")]
    public void A_plugin_never_keeps_a_player_from_getting_the_result(string how, string logged)
    {
        Settles broken = new((inventory, _, _) => how switch
        {
            "throws" => throw new InvalidOperationException("on purpose"),
            "null" => null!,
            "invalid" => inventory with { Experience = -1 },
            _ => inventory with { Quests = [new PlayerQuestState(1, QuestStatuses.Accepted, [], new string('x', 2000000), 0)] },
        });
        Settles after = new((inventory, _, _) => inventory with { Experience = inventory.Experience + 1 });
        InventoryStore store = Create(Started(broken, after));

        Assert.Equal(RaidSettlement.Saved, store.Settle(Reserve(store, RaidOutcomes.Extracted) with { Experience = 70 }, s_now));

        PlayerInventory saved = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory;
        Assert.Equal((71, null), (saved.Experience, saved.RaidTicketId));
        Assert.Contains("\"plugin\":\"tested-0\",\"hook\":\"ChangeSettledInventory\"", _log.ToString(), StringComparison.Ordinal);
        Assert.Contains(logged, _log.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tested-1", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_plugin_gets_only_what_its_own_half_sent_and_cannot_change_what_is_Hosts()
    {
        List<(string? FromRaid, bool Others)> got = [];
        Settles first = new((inventory, result, fromRaid) =>
        {
            got.Add((fromRaid?.ToJsonString(), result.Plugins is not null));
            return inventory with { Revision = 99, RaidTicketId = result.TicketId, OperationReceipts = [new InventoryOperationReceipt("", "")] };
        });
        Settles second = new((inventory, result, fromRaid) =>
        {
            got.Add((fromRaid?.ToJsonString(), result.Plugins is not null));
            return inventory;
        });
        InventoryStore store = Create(Started(first, second));
        RaidResult result = Reserve(store, RaidOutcomes.Lost) with { Plugins = Sent("tested-0", "[1]") };

        Assert.Equal(RaidSettlement.Saved, store.Settle(result, s_now));

        Assert.Equal([("[1]", false), (null, false)], got);
        PlayerInventory saved = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory;
        Assert.Equal((result.Revision + 1, null), (saved.Revision, saved.RaidTicketId));
        Assert.Empty(saved.OperationReceipts);
        Assert.Empty(_log.ToString());
    }

    [Fact]
    public void A_result_Host_refuses_never_reaches_a_plugin()
    {
        InventoryStore store = Create(Started(new Settles((_, _, _) => throw new InvalidOperationException("asked"))));
        RaidResult result = Reserve(store, RaidOutcomes.Lost);

        Assert.Throws<InvalidDataException>(() => store.Settle(result with { Revision = result.Revision + 5 }, s_now));

        Assert.Empty(_log.ToString());
    }

    [Fact]
    public void Each_plugin_keeps_data_of_its_own()
    {
        Settles first = new((inventory, _, _) => inventory);
        Settles second = new((inventory, _, _) => inventory);
        Started(first, second).Start(null!, id => new PluginStore(id, _database.Store));
        IPluginStore one = first.Store;
        IPluginStore two = second.Store;
        Assert.Null(one.Read<Losses>("season"));
        Assert.Null(one.ReadPlayer<Losses>(TestDatabase.UserId));

        one.Write("season", new Losses(1, "x", long.MaxValue));
        two.Write("season", new Losses(2, "", 0));
        one.WritePlayer(TestDatabase.UserId, new Losses(3, "", 0));
        two.WritePlayer(TestDatabase.UserId, new Losses(4, "", 0));
        one.Write("season", new Losses(5, "x", long.MaxValue));

        Losses season = one.Read<Losses>("season")!;
        Assert.Equal((5, "x", long.MaxValue), (season.Raiders, season.LastCause, season.Number));
        Assert.Equal(new Losses(2, "", 0), two.Read<Losses>("season"));
        Assert.Equal((3, 4), (one.ReadPlayer<Losses>(TestDatabase.UserId)!.Raiders, two.ReadPlayer<Losses>(TestDatabase.UserId)!.Raiders));

        // A version of the plugin that knows less, and one that knows other things.
        Fewer fewer = new(5);
        Assert.Equal(fewer.Raiders, one.Read<Fewer>("season")!.Raiders);
        Assert.Contains("the stored data for \"season\" does not fit String", Assert.Throws<PluginException>(() => one.Read<string>("season")).Message, StringComparison.Ordinal);

        one.Write<Losses>("season", null);
        one.WritePlayer<Losses>(TestDatabase.UserId, null);
        Assert.Null(one.Read<Losses>("season"));
        Assert.Null(one.ReadPlayer<Losses>(TestDatabase.UserId));
        Assert.Equal(4, two.ReadPlayer<Losses>(TestDatabase.UserId)!.Raiders);
    }

    [Fact]
    public void Deleting_an_account_deletes_what_plugins_keep_for_it_and_nothing_else()
    {
        PluginStore store = new("tested", _database.Store);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        store.Write("season", new Losses(1, "", 0));
        store.WritePlayer(TestDatabase.UserId, new Losses(2, "", 0));

        Assert.NotNull(accounts.Delete(TestDatabase.AccountName));

        Assert.Null(store.ReadPlayer<Losses>(TestDatabase.UserId));
        Assert.Equal(1, store.Read<Losses>("season")!.Raiders);
        Assert.Contains("there is no such account", Assert.Throws<PluginException>(() => store.WritePlayer(TestDatabase.UserId, new Losses(3, "", 0))).Message, StringComparison.Ordinal);
        Assert.Equal(0, _database.Native.GetCollection<BsonDocument>("pluginPlayerData").CountDocuments(FilterDefinition<BsonDocument>.Empty,
            cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData("two:parts")]
    [InlineData("two words")]
    [InlineData("é")]
    public void A_key_is_a_plain_word(string key)
    {
        PluginStore store = new("tested", _database.Store);
        Assert.Contains("a key has 1 to 100", Assert.Throws<PluginException>(() => store.Write(key, "x")).Message, StringComparison.Ordinal);
        Assert.Contains("a key has 1 to 100", Assert.Throws<PluginException>(() => store.Read<string>(key)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Data_has_a_largest_size()
    {
        PluginStore store = new("tested", _database.Store);
        string largest = new('x', PluginStore.MaximumBytes - 2);
        store.Write("text", largest);

        PluginException error = Assert.Throws<PluginException>(() => store.Write("text", largest + "x"));

        Assert.Contains("it has 262145 bytes as JSON, and the most is 262144", error.Message, StringComparison.Ordinal);
        Assert.Equal(largest, store.Read<string>("text"));
        Assert.Throws<PluginException>(() => store.WritePlayer(TestDatabase.UserId, largest + "x"));
        Assert.Throws<PluginException>(() => store.Write(new string('k', 101), "x"));
    }

    private static Dictionary<string, JsonElement> Sent(string plugin, string json)
    {
        Dictionary<string, JsonElement> results = [];
        PluginResults.Add(results, plugin, JsonNode.Parse(json)!);
        return results;
    }

    private static RaidResult Reserve(InventoryStore store, string outcome)
    {
        string ticket = Guid.NewGuid().ToString("D");
        return new RaidResult(ticket, TestDatabase.UserId, store.Reserve(ticket).Revision, outcome, []);
    }

    private InventoryStore Create(HostPlugins plugins)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real, plugins: plugins);
        store.InitializeLayout(s_now);
        return store;
    }

    private HostPlugins Started(params HostPlugin[] plugins)
    {
        for (int place = 0; place < plugins.Length; place++)
        {
            plugins[place].Plugin = new NamedContext($"tested-{place}");
        }

        return new HostPlugins(plugins, new JsonEventLog(_log));
    }

    private sealed record Losses(int Raiders, string LastCause, long Number);

    private sealed record Fewer(int Raiders);

    private sealed class Settles(Func<PlayerInventory, RaidResult, JsonNode?, PlayerInventory> change) : HostPlugin
    {
        public override PlayerInventory ChangeSettledInventory(PlayerInventory inventory, RaidResult result, JsonNode? fromRaid) => change(inventory, result, fromRaid);
    }

    internal sealed class NamedContext(string id) : IPluginContext
    {
        public string Id => id;

        public void Log(string message)
        {
        }

        public T Settings<T>()
            where T : class => throw new NotSupportedException();
    }
}
