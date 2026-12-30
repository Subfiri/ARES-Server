using Ares.Common.Testing;
using Ares.Host.Services.Inventory;

namespace Ares.Host.Tests;

/// <summary>Tests for the <c>station</c> Host console command.</summary>
public sealed class HostCommandsStationsTests : IDisposable
{
    private readonly Lazy<TestDatabase> _database = new();

    [RealDataFact]
    public void Lists_owned_workshop_stations_in_slot_order()
    {
        InventoryStore store = Create();
        List<string> replies = [];

        HostCommands.StationForPlayer("alice", store, [], menuInventorySync: false, replies.Add);

        Assert.Equal(2, replies.Count);
        Assert.Equal("alice has 1 workshop station(s):", replies[0]);
        Assert.Contains("slot 0:", replies[1], StringComparison.Ordinal);
        Assert.Contains("DA_Item_Smelter_01", replies[1], StringComparison.Ordinal);
    }

    [RealDataFact]
    public void Set_installs_new_station_and_changes_its_level_in_place()
    {
        InventoryStore store = Create();
        List<string> replies = [];

        HostCommands.StationForPlayer("alice", store, ["set", "DA_Item_ExplosiveBench_01"], menuInventorySync: false, replies.Add);
        Assert.Equal("Set alice station to DA_Item_ExplosiveBench_01. Start a fresh client to refresh inventory.", Assert.Single(replies));

        long lvl1 = store.Catalog.StationAssetId("DA_Item_ExplosiveBench_01")!.Value;
        PlayerStation installed = Assert.Single(store.Inventory.Workshop!.Stations, s => s.AssetId == lvl1);

        replies.Clear();
        HostCommands.StationForPlayer("alice", store, ["set", "DA_Item_ChamberStation_ExplosiveBench_03"], menuInventorySync: true, replies.Add);
        Assert.Equal("Set alice station to DA_Item_ChamberStation_ExplosiveBench_03. Clients at the main menu show it within 15 seconds.", Assert.Single(replies));

        long lvl3 = store.Catalog.StationAssetId("DA_Item_ChamberStation_ExplosiveBench_03")!.Value;
        PlayerStation upgraded = Assert.Single(store.Inventory.Workshop!.Stations, s => s.AssetId == lvl3);
        Assert.Equal(installed.Slot, upgraded.Slot);

        replies.Clear();
        HostCommands.StationForPlayer("alice", store, ["set", "DA_Item_ChamberStation_ExplosiveBench_02"], menuInventorySync: false, replies.Add);
        long lvl2 = store.Catalog.StationAssetId("DA_Item_ChamberStation_ExplosiveBench_02")!.Value;
        PlayerStation downgraded = Assert.Single(store.Inventory.Workshop!.Stations, s => s.AssetId == lvl2);
        Assert.Equal(installed.Slot, downgraded.Slot);
    }

    [RealDataFact]
    public void Set_rejects_unknown_or_non_station_names_and_bad_usage()
    {
        InventoryStore store = Create();
        long initialRevision = store.Inventory.Revision;
        List<string> replies = [];

        HostCommands.StationForPlayer("alice", store, ["set", "DA_Item_AdrenalinShot"], menuInventorySync: false, replies.Add);
        Assert.Equal("Unknown workshop station DA_Item_AdrenalinShot.", Assert.Single(replies));

        replies.Clear();
        HostCommands.StationForPlayer("alice", store, ["set"], menuInventorySync: false, replies.Add);
        Assert.Equal("Use station <account> [set <technical-name>]. Type help for details.", Assert.Single(replies));

        Assert.Equal(initialRevision, store.Inventory.Revision);
    }

    [Fact]
    public static void Synthetic_shipped_workshop_station_order_is_unique_and_self_maps_first_level()
    {
        IReadOnlyList<long> stations = TestCatalog.Content.Workshop.StationOrder;

        Assert.NotEmpty(stations);
        Assert.Equal(stations.Count, stations.Distinct().Count());
        Assert.DoesNotContain(0L, stations);
        Assert.All(stations, station => Assert.Equal(station, TestCatalog.Content.Workshop.FirstLevel(station)));
    }

    [Fact]
    public static void Synthetic_shipped_workshop_stations_all_have_definitions()
    {
        Assert.NotEmpty(TestCatalog.Content.Workshop.Definitions);
        Assert.All(TestCatalog.Content.Workshop.StationOrder, station =>
            Assert.Contains(TestCatalog.Content.Workshop.Definitions, def => def.GameAssetId == station));
    }

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Value.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    public void Dispose()
    {
        if (_database.IsValueCreated)
        {
            _database.Value.Dispose();
        }
    }
}
