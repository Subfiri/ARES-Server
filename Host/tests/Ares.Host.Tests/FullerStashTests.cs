using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

/// <summary>A stash that holds more items than it has slots, as after its size became smaller.</summary>
public sealed class FullerStashTests : IDisposable
{
    private const int Extra = 12;

    private readonly TestDatabase _database = new();
    private readonly StringWriter _log = new();

    private static int Capacity => TestCatalog.StashSlotCount;

    [Fact]
    public void The_player_loads_with_every_item_and_sees_those_past_the_slots_in_none()
    {
        IReadOnlyList<OwnedItem> items = Overfill();
        string saved = _database.InventoryJson;

        InventoryStore store = Open();

        Assert.Equal(items, store.Inventory.Stash.Items);
        Assert.Equal((Capacity, Extra), Shown(store));
        Assert.Equal(saved, _database.InventoryJson);
        Assert.Contains($"\"stash_items\":{Capacity + Extra},\"stash_slots\":{Capacity}", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_goes_in_until_enough_is_out_and_the_others_take_the_free_slots()
    {
        _ = Overfill();
        InventoryStore store = Open();
        Assert.Throws<InvalidDataException>(() => store.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch));
        Assert.Equal(Capacity + Extra, store.Inventory.Stash.Items.Count);

        Sell(store, 1);
        Assert.Equal((Capacity, Extra - 1), Shown(store));

        Sell(store, Extra);
        Assert.Equal((Capacity - 1, 0), Shown(store));
        store.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch);
        Assert.Equal(Capacity, store.Inventory.Stash.Items.Count);
    }

    [Fact]
    public void An_item_without_a_slot_can_be_equipped_and_sold()
    {
        _ = Overfill();
        InventoryStore store = Open();
        HashSet<string> placed = [.. store.Snapshot.Items.SelectMany(item => item.Slots)];
        OwnedItem[] over = [.. store.Inventory.Stash.Items.Where(item => !placed.Contains(item.InstanceId))];
        string slot = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.BackpackContainer).Slots[0];

        ServiceReply equipped = store.Commit(new InventoryOperationsRequest([new SetItemParents(over[0].InstanceId, [slot])], ""), DateTimeOffset.UnixEpoch);
        ServiceReply sold = store.Commit(new InventoryOperationsRequest([new ScrapItem(over[1].InstanceId, over[1].Quantity)], ""), DateTimeOffset.UnixEpoch);

        Assert.Equal((200, 200), (equipped.StatusCode, sold.StatusCode));
        Assert.Equal(over[0].InstanceId, Assert.Single(store.Inventory.Loadout.Backpack.Items).InstanceId);
        Assert.Equal((Capacity, Extra - 2), Shown(store));
    }

    [Fact]
    public void A_raid_can_be_reserved_and_released()
    {
        IReadOnlyList<OwnedItem> items = Overfill();
        InventoryStore store = Open();
        string ticket = Guid.NewGuid().ToString("D");

        _ = store.Reserve(ticket);
        store.Release(ticket);

        Assert.Equal(items, store.Inventory.Stash.Items);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_a_player_extracts_with_is_kept(bool freeLoadout)
    {
        IReadOnlyList<OwnedItem> items = Overfill();
        InventoryStore store = Open();
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket, freeLoadout ? PlayerInventory.Empty.Loadout : null);
        CarriedItem[] loot = [.. Enumerable.Range(0, 3).Select(slot => new CarriedItem(CarriedPlaces.Backpack, slot,
            new InventoryItem($"loot-{slot}", TestCatalog.Asset(ItemTechnicalNames.RubberDuck), 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "", 0)))];

        Assert.Equal(RaidSettlement.Saved,
            store.Settle(new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, loot), DateTimeOffset.UnixEpoch));

        PlayerInventory after = Open().Inventory;
        Assert.Null(after.RaidTicketId);
        Assert.Equal(items, after.Stash.Items.Take(items.Count));
        IReadOnlyList<OwnedItem> kept = freeLoadout ? [.. after.Stash.Items.Skip(items.Count)] : after.Loadout.Backpack.Items;
        Assert.Equal(loot.Select(item => item.Item.InstanceId), kept.Select(item => item.InstanceId));
    }

    [Fact]
    public void A_size_the_content_no_longer_has_becomes_the_largest()
    {
        IReadOnlyList<OwnedItem> items = Overfill();
        string saved = _database.InventoryJson;
        string unknown = saved.Replace($"\"containerAssetId\" : {TestCatalog.StashContainer}", "\"containerAssetId\" : 123456789", StringComparison.Ordinal);
        Assert.NotEqual(saved, unknown);
        _database.ReplaceInventory(unknown);

        InventoryStore store = Open();

        Assert.Equal(TestCatalog.Content.Stash.Tiers[^1].GameAssetId, store.Inventory.Stash.ContainerAssetId);
        Assert.Equal(items, store.Inventory.Stash.Items);
        Assert.Equal((items.Count, 0), Shown(store));
        Assert.Contains("\"player_data\":\"unknown_stash_container\"", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Loot_is_kept_only_up_to_the_slots_of_the_largest_stash()
    {
        int largest = TestCatalog.Real.StashCapacity(new PlayerStash(TestCatalog.Content.Stash.Tiers[^1].GameAssetId, [])
        {
            BonusContainerAssetId = TestCatalog.Content.Stash.BonusTiers[^1].GameAssetId,
            ExpeditionContainerAssetId = TestCatalog.Content.Stash.ExpeditionTiers[^1].GameAssetId,
        });
        _ = Overfill();
        InventoryStore store = Open();
        for (int raid = 0; store.Inventory.Stash.Items.Count < largest; raid++)
        {
            Assert.True(raid < largest);
            Extract(store, $"raid-{raid}", 10);
        }

        Extract(store, "last", 3);

        Assert.Equal(largest, store.Inventory.Stash.Items.Count);
        Assert.Contains("\"stacks_lost\":3", _log.ToString(), StringComparison.Ordinal);
        return;

        static void Extract(InventoryStore store, string id, int stacks)
        {
            string ticket = Guid.NewGuid().ToString("D");
            PlayerLoadout reserved = store.Reserve(ticket, PlayerInventory.Empty.Loadout);
            CarriedItem[] loot = [.. Enumerable.Range(0, stacks).Select(slot => new CarriedItem(CarriedPlaces.Backpack, slot,
                new InventoryItem($"{id}-{slot}", TestCatalog.Asset(ItemTechnicalNames.RubberDuck), 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "", 0)))];
            Assert.Equal(RaidSettlement.Saved,
                store.Settle(new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, loot), DateTimeOffset.UnixEpoch));
        }
    }

    [Fact]
    public void An_item_can_be_swapped_with_a_carried_one_but_not_put_in()
    {
        _ = Overfill();
        InventoryStore store = Open();
        string slot = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.BackpackContainer).Slots[0];
        string[] shown = [.. store.Snapshot.Items.Where(item => store.Inventory.Stash.Items.Any(owned => owned.InstanceId == item.InstanceId)).Select(item => item.InstanceId)];
        string stashSlot = store.Snapshot.Items.Single(item => item.Slots.Contains(shown[1])).InstanceId;
        Assert.Equal(200, Move(new SetItemParents(shown[0], [slot])));

        Assert.Equal(400, Move(new SetItemParents(shown[0], [stashSlot]), new SetItemParents(shown[1], [stashSlot])));
        int before = store.Inventory.Stash.Items.Count;
        Assert.Equal(200, Move(new SetItemParents(shown[0], [stashSlot]), new SetItemParents(shown[1], [slot])));

        PlayerInventory after = Open().Inventory;
        Assert.Equal(before, after.Stash.Items.Count);
        Assert.Equal(shown[1], Assert.Single(after.Loadout.Backpack.Items).InstanceId);
        Assert.Contains(after.Stash.Items, item => item.InstanceId == shown[0]);
        return;

        int Move(params SetItemParents[] moves) => store.Commit(new InventoryOperationsRequest(moves, ""), DateTimeOffset.UnixEpoch).StatusCode;
    }

    // As after the backpack had more slots, got an item into one of them and then lost it, also while a raid is on.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_carried_item_whose_slot_is_gone_goes_to_the_stash(bool reserved)
    {
        InventoryStore store = Open();
        store.Import(TestStash.Full(store.Inventory), store.Inventory.Revision);
        OwnedItem[] carried = [.. Enumerable.Range(0, 2).Select(slot =>
            new OwnedItem($"carried-{slot}", ItemTechnicalNames.RubberDuck, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "test", 0) { Slot = slot })];
        store.Import(store.Inventory with { Loadout = store.Inventory.Loadout with { Backpack = new PlayerItemContainer(carried) } }, store.Inventory.Revision);
        string ticket = Guid.NewGuid().ToString("D");
        if (reserved)
        {
            _ = store.Reserve(ticket);
            Assert.Equal(1, _database.Native.GetCollection<BsonDocument>("raidReservations")
                .UpdateOne(FilterDefinition<BsonDocument>.Empty, Builders<BsonDocument>.Update.Set("loadout.backpack.items.1.slot", 200),
                    cancellationToken: TestContext.Current.CancellationToken).ModifiedCount);
        }

        Assert.Equal(1, _database.Accounts.UpdateOne(FilterDefinition<BsonDocument>.Empty,
            Builders<BsonDocument>.Update.Set("inventory.loadout.backpack.items.1.slot", 200), cancellationToken: TestContext.Current.CancellationToken).ModifiedCount);

        store = Open();
        if (reserved)
        {
            Assert.DoesNotContain(store.Reserve(ticket).Items, item => item.InstanceId == carried[1].InstanceId);
            store.Release(ticket);
        }

        PlayerInventory after = Open().Inventory;
        Assert.Equal([carried[0]], after.Loadout.Backpack.Items);
        Assert.Equal(Capacity + 1, after.Stash.Items.Count);
        Assert.Equal(carried[1] with { Slot = null }, after.Stash.Items[^1]);
        Assert.Contains("\"player_data\":\"carried_without_slot\"", _log.ToString(), StringComparison.Ordinal);
    }

    // Saves more items than the first size of the stash has slots, as a bigger one held them.
    private IReadOnlyList<OwnedItem> Overfill()
    {
        InventoryStore store = Open();
        string first = $"\"containerAssetId\" : {TestCatalog.StashContainer}";
        long bigger = TestStash.Next(TestCatalog.StashContainer);
        PlayerInventory full = TestStash.Full(store.Inventory with { Stash = store.Inventory.Stash with { ContainerAssetId = bigger } });
        store.Import(full with { Stash = full.Stash with { Items = [.. full.Stash.Items.Take(Capacity + Extra)] } }, store.Inventory.Revision);
        string saved = _database.InventoryJson;
        string smaller = saved.Replace($"\"containerAssetId\" : {bigger}", first, StringComparison.Ordinal);
        Assert.NotEqual(saved, smaller);
        _database.ReplaceInventory(smaller);
        return [.. full.Stash.Items.Take(Capacity + Extra)];
    }

    private InventoryStore Open()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real, new JsonEventLog(_log));
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    // How many stash items the game is shown in a slot, and how many in none.
    private static (int Placed, int Over) Shown(InventoryStore store)
    {
        HashSet<string> placed = [.. store.Snapshot.Items.SelectMany(item => item.Slots)];
        HashSet<string> owned = [.. store.Inventory.Stash.Items.Select(item => item.InstanceId)];
        ILookup<bool, string> shown = store.Snapshot.Items.Select(item => item.InstanceId).Where(owned.Contains).ToLookup(placed.Contains);
        return (shown[true].Count(), shown[false].Count());
    }

    private static void Sell(InventoryStore store, int count)
    {
        ServiceReply reply = store.Commit(new InventoryOperationsRequest(
            [.. store.Inventory.Stash.Items.Take(count).Select(item => new ScrapItem(item.InstanceId, item.Quantity))], ""), DateTimeOffset.UnixEpoch);
        Assert.Equal(200, reply.StatusCode);
    }

    public void Dispose()
    {
        _database.Dispose();
        _log.Dispose();
    }
}
