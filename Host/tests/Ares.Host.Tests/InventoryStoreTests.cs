using Ares.Common.Game.Inventory;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Persistence;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

public sealed class InventoryStoreTests : IDisposable
{
    private readonly TestDatabase _database = new();

    [Fact]
    public void Positive_stash_capacity_prevents_repeated_provisioning_even_after_items_are_removed()
    {
        InventoryStore store = Create();
        OwnedItem duck = Assert.Single(store.Inventory.Stash.Items);
        Assert.Equal(ItemTechnicalNames.RubberDuck, duck.Type);
        Assert.Equal(TestCatalog.StashSlotCount, TestCatalog.Real.StashCapacity(store.Inventory.Stash));
        Assert.Equal(TestCatalog.Real.LoadoutCapacity(PlayerInventory.Empty.Loadout, InventoryArea.Backpack),
            TestCatalog.Real.LoadoutCapacity(store.Inventory.Loadout, InventoryArea.Backpack));
        long revision = store.Inventory.Revision;
        store.InitializeLayout(DateTimeOffset.UnixEpoch.AddDays(1));
        Assert.Equal(revision, store.Inventory.Revision);
        PlayerInventory cleared = store.Inventory with { Stash = store.Inventory.Stash with { Items = [] } };
        store.Import(cleared, revision);
        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        restarted.InitializeLayout(DateTimeOffset.UnixEpoch.AddDays(2));
        Assert.Equal(0, restarted.Inventory.ItemCount);
        Assert.Equal(TestCatalog.StashSlotCount, TestCatalog.Real.StashCapacity(restarted.Inventory.Stash));
        Assert.Equal(revision + 1, restarted.Inventory.Revision);
    }

    [Fact]
    public void Empty_slots_and_shared_definitions_are_generated_with_stable_ids_not_persisted()
    {
        InventoryStore store = Create();
        InventorySnapshot snapshot = store.Snapshot;
        // 832 inventory nodes (the Bonus stash slot and its empty first tier among them, and every augment frame the menu
        // keeps present), 127 customization nodes, 11 workshop nodes (its root, room slot, room, seven station slots and
        // first station), Scrappy, 4 unlock items, who sells the Outpost, and 29 emote nodes (the root, two wheels in their
        // slots, their sixteen action slots and the eight emotes of the default wheel).
        Assert.Equal(1005, snapshot.Items.Count);
        // The stash's content slot is also every augment frame's backpack slot, so all of them count here.
        Assert.Equal(365, snapshot.Items.Count(item => item.GameAssetId == TestCatalog.StashContentSlot));
        Assert.Equal(1, store.Inventory.ItemCount);
        BsonDocument saved = _database.Account["inventory"].AsBsonDocument;
        Assert.False(saved.Contains("snapshot"));
        Assert.False(saved.Contains("definitions"));
        InventorySnapshot restarted = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Snapshot;
        Assert.True(InventorySnapshots.Same(new PlayerLoadout(snapshot.UserId, snapshot.Revision, snapshot.Items),
            new PlayerLoadout(restarted.UserId, restarted.Revision, restarted.Items)));
        Assert.DoesNotContain(InventorySnapshots.Loadout(snapshot).Items, item => item.GameAssetId == TestCatalog.Asset(ItemTechnicalNames.RubberDuck));
    }

    [Fact]
    public void Stash_capacity_can_grow_without_adding_stored_slot_objects()
    {
        InventoryStore store = Create();
        string itemId = Assert.Single(store.Inventory.Stash.Items).InstanceId;
        long next = TestStash.Next(TestCatalog.StashContainer);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { ContainerAssetId = next } }, store.Inventory.Revision);
        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        Assert.Equal(88, TestCatalog.Real.StashCapacity(restarted.Inventory.Stash));
        Assert.Equal(itemId, Assert.Single(restarted.Inventory.Stash.Items).InstanceId);
        InventoryItem stash = Assert.Single(restarted.Snapshot.Items, item => item.GameAssetId == next);
        Assert.Equal(88, stash.Slots.Count);
        ItemDescription definition = Assert.Single(restarted.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions, item => item.GameAssetId == next);
        Assert.Equal(88, Assert.IsType<ItemSlotArray>(definition.SlotConfig).NumberOfSlots);
        Assert.Single(_database.Account["inventory"]["stash"]["items"].AsBsonArray);
    }

    [Fact]
    public void Saved_loadout_has_four_single_equipment_slots_and_four_item_containers()
    {
        InventoryStore store = Create();
        BsonDocument loadout = _database.Account["inventory"]["loadout"].AsBsonDocument;
        Assert.Equal(["augment", "auxiliary", "backpack", "mainWeapon", "quickUse", "safePockets", "secondaryWeapon", "shield"], loadout.Names.Order(StringComparer.Ordinal));
        foreach (string slot in new[] { "augment", "shield", "mainWeapon", "secondaryWeapon" })
        {
            Assert.True(loadout[slot].IsBsonNull);
        }

        foreach (string container in new[] { "backpack", "quickUse", "safePockets", "auxiliary" })
        {
            Assert.Equal(["items"], loadout[container].AsBsonDocument.Names.Order(StringComparer.Ordinal));
            Assert.Empty(loadout[container]["items"].AsBsonArray);
        }

        PlayerInventory state = store.Inventory;
        OwnedItem duck = Assert.Single(state.Stash.Items);
        state = state with { Stash = state.Stash with { Items = [] } };
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Loadout = state.Loadout with { Augment = duck } }, state.Revision));
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Loadout = state.Loadout with { Shield = duck } }, state.Revision));
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Loadout = state.Loadout with { MainWeapon = duck } }, state.Revision));
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Loadout = state.Loadout with { SecondaryWeapon = duck } }, state.Revision));
    }

    [Fact]
    public void Loadout_capacities_are_derived_from_shared_definitions_and_handoffs_store_only_items()
    {
        InventoryStore store = Create();
        foreach (long branch in new[] { TestCatalog.Branches.Backpack, TestCatalog.Branches.QuickUse, TestCatalog.Branches.SafePockets })
        {
            SingleItemSlot slot = Assert.IsType<SingleItemSlot>(TestCatalog.Real.ByAsset[branch].SlotConfig);
            int capacity = checked((int)Assert.IsType<ItemSlotArray>(TestCatalog.Real.ByAsset[slot.DefaultSlotAssetId].SlotConfig).NumberOfSlots);
            InventoryItem container = Assert.Single(store.Snapshot.Items, item => item.GameAssetId == slot.DefaultSlotAssetId);
            Assert.Equal(capacity, container.Slots.Count);
            ItemDescription definition = Assert.Single(store.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions, item => item.GameAssetId == slot.DefaultSlotAssetId);
            Assert.Equal(capacity, Assert.IsType<ItemSlotArray>(definition.SlotConfig).NumberOfSlots);
        }

        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout frozen = store.Reserve(ticket);
        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        Assert.True(InventorySnapshots.Same(frozen, restarted.Reserve(ticket)));
        BsonDocument record = _database.Native.GetCollection<BsonDocument>("raidReservations")
            .Find(new BsonDocument("ticketId", ticket)).Single(TestContext.Current.CancellationToken);
        foreach (string container in new[] { "backpack", "quickUse", "safePockets" })
        {
            Assert.Equal(["items"], record["loadout"][container].AsBsonDocument.Names);
        }
    }

    [Fact]
    public void Items_must_fit_the_derived_loadout_capacity()
    {
        InventoryStore store = Create();
        int capacity = TestCatalog.Real.LoadoutCapacity(store.Inventory.Loadout, InventoryArea.Backpack);
        OwnedItem duck = Assert.Single(store.Inventory.Stash.Items) with { Slot = capacity - 1 };
        PlayerLoadoutState loadout = store.Inventory.Loadout with { Backpack = new PlayerItemContainer([duck]) };
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] }, Loadout = loadout }, store.Inventory.Revision);
        string saved = _database.InventoryJson;
        Assert.Throws<InvalidDataException>(() => store.Import(store.Inventory with
        {
            Loadout = loadout with { Backpack = new PlayerItemContainer([duck with { Slot = capacity }]) },
        }, store.Inventory.Revision));
        Assert.Equal(saved, _database.InventoryJson);
        Assert.Equal(capacity - 1, Assert.Single(new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory.Loadout.Backpack.Items).Slot);
    }

    [Fact]
    public void Reservations_survive_restarts_outside_the_player_inventory_and_release_atomically()
    {
        InventoryStore store = Create();
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout frozen = store.Reserve(ticket);
        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        Assert.True(InventorySnapshots.Same(frozen, restarted.Reserve(ticket)));
        Assert.Equal(ticket, restarted.ReservedTicketId);
        BsonDocument reservation = Assert.Single(_database.Native.GetCollection<BsonDocument>("raidReservations").Find(FilterDefinition<BsonDocument>.Empty).ToList(TestContext.Current.CancellationToken));
        Assert.True(reservation.Contains("loadout"));
        Assert.False(_database.Account["inventory"].AsBsonDocument.Contains("reservation"));
        Assert.Throws<InvalidOperationException>(() => restarted.Reserve(Guid.NewGuid().ToString("D")));
        Assert.Throws<InvalidOperationException>(() => restarted.Import(restarted.Inventory, restarted.Inventory.Revision));
        restarted.Release(Guid.NewGuid().ToString("D"));
        Assert.Equal(ticket, restarted.ReservedTicketId);
        restarted.Release(ticket);
        Assert.Null(new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).ReservedTicketId);
        Assert.Equal(0, _database.Native.GetCollection<BsonDocument>("raidReservations").CountDocuments(FilterDefinition<BsonDocument>.Empty,
            cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_failed_reservation_write_rolls_back_the_operational_record_too()
    {
        InventoryStore store = Create();
        _database.Native.RunCommand<BsonDocument>(new BsonDocument
        {
            ["collMod"] = "accounts",
            ["validator"] = new BsonDocument("inventory.raidTicketId", new BsonDocument("$exists", false)),
        }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Throws<PersistenceException>(() => store.Reserve(Guid.NewGuid().ToString("D")));
        Assert.Null(store.ReservedTicketId);
        Assert.Equal(0, _database.Native.GetCollection<BsonDocument>("raidReservations").CountDocuments(FilterDefinition<BsonDocument>.Empty,
            cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Invalid_quantities_types_positions_and_stale_imports_leave_the_database_unchanged()
    {
        InventoryStore store = Create();
        PlayerInventory state = store.Inventory;
        OwnedItem duck = Assert.Single(state.Stash.Items);
        string saved = _database.InventoryJson;
        Assert.Throws<InvalidOperationException>(() => store.Import(state, state.Revision - 1));
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Stash = state.Stash with { Items = [duck with { Quantity = 16 }] } }, state.Revision));
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Stash = state.Stash with { Items = [duck with { Type = "UnknownItem" }] } }, state.Revision));
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Stash = state.Stash with { Items = [duck with { Slot = 0 }] } }, state.Revision));
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Loadout = state.Loadout with { Backpack = new PlayerItemContainer([duck with { Slot = 99 }]) } }, state.Revision));
        Assert.Throws<InvalidDataException>(() => store.Import(state with { Stash = state.Stash with { Items = [duck, duck] } }, state.Revision));
        Assert.Equal(saved, _database.InventoryJson);
    }

    [Fact]
    public void A_rejected_database_write_does_not_publish_the_new_state()
    {
        InventoryStore store = Create();
        long revision = store.Inventory.Revision;
        _database.Native.RunCommand<BsonDocument>(new BsonDocument
        {
            ["collMod"] = "accounts",
            ["validator"] = new BsonDocument("inventory.revision", revision),
        }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Throws<PersistenceException>(() => store.Import(
            store.Inventory with { Stash = store.Inventory.Stash with { ContainerAssetId = TestStash.Next(TestCatalog.StashContainer) } }, revision));
        Assert.Equal(revision, store.Inventory.Revision);
        Assert.Equal(TestCatalog.StashSlotCount, TestCatalog.Real.StashCapacity(store.Inventory.Stash));
    }

    [Fact]
    public void Invalid_documents_fail_instead_of_resetting_player_data()
    {
        InventoryStore store = Create();
        BsonDocument inventory = _database.Account["inventory"].AsBsonDocument;
        inventory["stash"]["items"][0]["quantity"] = 0;
        _database.ReplaceInventory(inventory.ToJson());
        Assert.Throws<InvalidDataException>(() => new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real));
        Assert.Throws<InvalidDataException>(() => store.Snapshot);
    }

    [Fact]
    public void Settle_extracted_loot_lands_in_the_backpack_and_releases_the_reservation_once()
    {
        InventoryStore store = Equipped();
        store.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch.AddDays(1));
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        PlayerInventory before = store.Inventory;
        OwnedItem augment = before.Loadout.Augment!;
        CarriedItem duck = NewDuck(CarriedPlaces.Backpack, 3);
        DateTimeOffset now = DateTimeOffset.UnixEpoch.AddDays(3);
        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted,
            [Carried(CarriedPlaces.Augment, 0, augment), Carried(CarriedPlaces.SafePockets, 0, before.Loadout.SafePockets.Items[0]), duck]);

        Assert.Equal(RaidSettlement.Saved, store.Settle(result, now));

        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        PlayerInventory after = restarted.Inventory;
        Assert.Equal(before.Revision + 1, after.Revision);
        Assert.Null(after.RaidTicketId);
        Assert.Equal(TestCatalog.Real.StashCapacity(before.Stash), TestCatalog.Real.StashCapacity(after.Stash));
        Assert.Equal(before.Stash.Items, after.Stash.Items);
        Assert.Equal(augment, after.Loadout.Augment);
        Assert.Equal(before.Loadout.SafePockets.Items, after.Loadout.SafePockets.Items);
        OwnedItem looted = Assert.Single(after.Loadout.Backpack.Items);
        Assert.Equal(duck.Item.InstanceId, looted.InstanceId);
        Assert.Equal(ItemTechnicalNames.RubberDuck, looted.Type);
        Assert.Equal(3, looted.Slot);
        Assert.Equal(now.ToUnixTimeMilliseconds(), looted.UpdatedAt);
        Assert.NotEqual(augment.ETag, looted.ETag);
        Assert.Equal(0, ReservationCount());

        string saved = _database.InventoryJson;
        Assert.Equal(RaidSettlement.NotReserved, restarted.Settle(result, now.AddSeconds(1)));
        Assert.Equal(saved, _database.InventoryJson);
    }

    [Fact]
    public void Settle_rejects_a_stale_revision_and_keeps_the_reservation()
    {
        InventoryStore store = Equipped();
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        string saved = _database.InventoryJson;
        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision - 1, RaidOutcomes.Extracted, [NewDuck(CarriedPlaces.Backpack, 0)]);
        Assert.Throws<InvalidDataException>(() => store.Settle(result, DateTimeOffset.UnixEpoch));
        Assert.Equal(saved, _database.InventoryJson);
        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.Equal(1, ReservationCount());
    }

    [Theory]
    [InlineData("unsupported asset")]
    [InlineData("unsupported place")]
    [InlineData("over capacity")]
    [InlineData("over max stack")]
    [InlineData("stash id")]
    public void Settle_rejects_items_that_do_not_fit_and_saves_nothing(string problem)
    {
        InventoryStore store = Create();
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        OwnedItem stashDuck = Assert.Single(store.Inventory.Stash.Items);
        CarriedItem duck = NewDuck(CarriedPlaces.Backpack, 0);
        CarriedItem invalid = problem switch
        {
            "unsupported asset" => duck with { Item = duck.Item with { GameAssetId = TestCatalog.StashContainer } },
            "unsupported place" => duck with { Place = CarriedPlaces.Augment },
            "over capacity" => duck with { Slot = TestCatalog.Real.LoadoutCapacity(store.Inventory.Loadout, InventoryArea.Backpack) },
            "over max stack" => duck with { Item = duck.Item with { Amount = TestCatalog.Real.ByAsset[TestCatalog.Asset(ItemTechnicalNames.RubberDuck)].MaxAmount + 1 } },
            _ => Carried(CarriedPlaces.Backpack, 0, stashDuck),
        };
        string saved = _database.InventoryJson;
        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, [invalid]);
        Assert.Throws<InvalidDataException>(() => store.Settle(result, DateTimeOffset.UnixEpoch));
        Assert.Equal(saved, _database.InventoryJson);
        Assert.Equal(ticket, new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).ReservedTicketId);
        Assert.Equal(1, ReservationCount());
    }

    [Fact]
    public void Settle_a_lost_raid_keeps_only_the_safe_pocket_items()
    {
        InventoryStore store = Equipped();
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        OwnedItem pocketDuck = Assert.Single(store.Inventory.Loadout.SafePockets.Items);
        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Lost, [Carried(CarriedPlaces.SafePockets, 0, pocketDuck)]);
        Assert.Equal(RaidSettlement.Saved, store.Settle(result, DateTimeOffset.UnixEpoch.AddDays(3)));
        PlayerLoadoutState loadout = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory.Loadout;
        Assert.Null(loadout.Augment);
        Assert.Empty(loadout.Backpack.Items);
        Assert.Equal(pocketDuck, Assert.Single(loadout.SafePockets.Items));
    }

    [Fact]
    public void Settle_a_returned_loadout_keeps_only_what_the_player_still_held_of_it()
    {
        // The player gave one of the two pocket ducks away and dropped the backpack's.
        InventoryStore store = Equipped();
        PlayerInventory state = store.Inventory;
        OwnedItem augment = state.Loadout.Augment!;
        OwnedItem pocketDuck = Assert.Single(state.Loadout.SafePockets.Items) with { Quantity = 2 };
        OwnedItem dropped = pocketDuck with { InstanceId = Guid.NewGuid().ToString("D"), Slot = 1 };
        store.Import(state with
        {
            Loadout = state.Loadout with { SafePockets = new PlayerItemContainer([pocketDuck]), Backpack = new PlayerItemContainer([dropped]) },
        }, state.Revision);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);

        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Returned,
            [Carried(CarriedPlaces.Augment, 0, augment), Carried(CarriedPlaces.SafePockets, 0, pocketDuck with { Quantity = 1 })]);
        Assert.Equal(RaidSettlement.Saved, store.Settle(result, DateTimeOffset.UnixEpoch.AddDays(3)));

        PlayerLoadoutState loadout = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory.Loadout;
        Assert.Equal(augment, loadout.Augment);
        Assert.Empty(loadout.Backpack.Items);
        OwnedItem left = Assert.Single(loadout.SafePockets.Items);
        Assert.Equal((pocketDuck.InstanceId, 1L), (left.InstanceId, left.Quantity));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Settle_takes_a_returned_loadout_with_more_than_the_player_brought_as_a_lost_raid(bool found)
    {
        InventoryStore store = Equipped();
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        OwnedItem pocketDuck = Assert.Single(store.Inventory.Loadout.SafePockets.Items);
        CarriedItem[] more = found
            ? [Carried(CarriedPlaces.SafePockets, 0, pocketDuck), NewDuck(CarriedPlaces.Backpack, 0)]
            : [Carried(CarriedPlaces.Backpack, 0, pocketDuck with { Quantity = pocketDuck.Quantity + 1 })];

        // Refused, it would keep the reservation, which gives back everything they brought once it runs out.
        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Returned, more);
        Assert.Equal(RaidSettlement.SavedAsLost, store.Settle(result, DateTimeOffset.UnixEpoch.AddDays(3)));

        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        Assert.Null(restarted.ReservedTicketId);
        PlayerLoadoutState loadout = restarted.Inventory.Loadout;
        Assert.Null(loadout.Augment);
        Assert.Empty(loadout.Backpack.Items);
        Assert.Equal(found ? [pocketDuck] : [], loadout.SafePockets.Items);
        Assert.Equal(RaidSettlement.NotReserved, restarted.Settle(result, DateTimeOffset.UnixEpoch.AddDays(3)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Settle_takes_the_found_items_in_the_safe_pocket_of_a_returned_loadout(bool onTopOfABroughtStack)
    {
        InventoryStore store = Equipped();
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        OwnedItem pocketDuck = Assert.Single(store.Inventory.Loadout.SafePockets.Items);
        CarriedItem[] held = onTopOfABroughtStack
            ? [Carried(CarriedPlaces.SafePockets, 0, pocketDuck with { Quantity = pocketDuck.Quantity + 1 })]
            : [Carried(CarriedPlaces.Backpack, 0, pocketDuck), NewDuck(CarriedPlaces.SafePockets, 0)];

        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Returned, held);
        Assert.Equal(RaidSettlement.Saved, store.Settle(result, DateTimeOffset.UnixEpoch.AddDays(3)));

        PlayerLoadoutState loadout = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory.Loadout;
        CarriedItem pocket = held.Single(item => item.Place == CarriedPlaces.SafePockets);
        OwnedItem kept = Assert.Single(loadout.SafePockets.Items);
        Assert.Equal((pocket.Item.InstanceId, pocket.Item.Amount), (kept.InstanceId, kept.Quantity));
        Assert.Equal(held.Length - 1, loadout.Backpack.Items.Count);
    }

    [Fact]
    public void An_empty_loadout_is_reserved_and_settles()
    {
        InventoryStore store = Create();
        Assert.Equal(store.Inventory.Stash.Items.Count, store.Inventory.ItemCount);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        Assert.Equal(ticket, store.ReservedTicketId);
        Assert.Equal(1, ReservationCount());
        RaidResult result = new(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, [NewDuck(CarriedPlaces.QuickUse, 1)]);
        Assert.Equal(RaidSettlement.Saved, store.Settle(result, DateTimeOffset.UnixEpoch.AddDays(3)));
        PlayerInventory after = new InventoryStore(_database.Store, TestDatabase.UserId, TestCatalog.Real).Inventory;
        Assert.Null(after.RaidTicketId);
        Assert.Equal(reserved.Revision + 1, after.Revision);
        Assert.Equal(1, Assert.Single(after.Loadout.QuickUse.Items).Slot);
        Assert.Equal(0, ReservationCount());
    }

    private InventoryStore Equipped()
    {
        InventoryStore store = Create();
        store.AddItem(ItemTechnicalNames.CombatMk1, DateTimeOffset.UnixEpoch);
        PlayerInventory inventory = store.Inventory;
        OwnedItem augment = Assert.Single(inventory.Stash.Items, item => item.Type == ItemTechnicalNames.CombatMk1);
        OwnedItem duck = Assert.Single(inventory.Stash.Items, item => item.Type == ItemTechnicalNames.RubberDuck);
        store.Import(inventory with
        {
            Stash = inventory.Stash with { Items = [] },
            Loadout = inventory.Loadout with { Augment = augment, SafePockets = new PlayerItemContainer([duck with { Slot = 0 }]) },
        }, inventory.Revision);
        return store;
    }

    private static CarriedItem Carried(string place, int slot, OwnedItem item) => new(place, slot,
        new InventoryItem(item.InstanceId, TestCatalog.Definitions.AssetIds[item.Type], item.Quantity, [], item.Durability, item.MaxDurability, "", item.ETag, item.UpdatedAt));

    private static CarriedItem NewDuck(string place, int slot) => new(place, slot,
        new InventoryItem(Guid.NewGuid().ToString("D"), TestCatalog.Asset(ItemTechnicalNames.RubberDuck), 1, [], OwnedItem.FullDurability,
            OwnedItem.FullDurability, "", "", 0));

    private long ReservationCount() => _database.Native.GetCollection<BsonDocument>("raidReservations")
        .CountDocuments(FilterDefinition<BsonDocument>.Empty, cancellationToken: TestContext.Current.CancellationToken);

    private InventoryStore Create()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    public void Dispose() => _database.Dispose();
}
