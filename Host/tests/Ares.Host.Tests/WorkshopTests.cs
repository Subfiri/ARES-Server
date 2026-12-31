using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using static Ares.Host.Tests.WorkshopScenarios;

namespace Ares.Host.Tests;

/// <summary>Real-data tier: every station, recipe, upgrade and repair of the default content works on a player's inventory.</summary>
public sealed class WorkshopTests : IDisposable
{
    private const double Worn = 0.3;

    // The stations of the default room, in the order the game's workshop has them.
    private static readonly string[] s_shownStations =
    [
        "DA_Item_Smelter_01", "DA_Item_WeaponBench_01", "DA_Item_ArmorBench_01", "DA_Item_ItemBench_01", "DA_Item_PotionStation_01",
        "DA_Item_AssemblyStation_01", "DA_Item_ExplosiveBench_01",
    ];

    // The default content without its station order: every station stands where the player builds it.
    private static readonly Lazy<InventoryCatalog> s_unordered = new(CreateUnordered, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly Lazy<TestDatabase> _database = new(() => new TestDatabase());

    private static WorkshopContent Workshop => TestCatalog.Content.Workshop;

    [RealDataFact]
    public void A_new_workshop_holds_the_starting_station_in_its_first_slot()
    {
        InventoryStore store = Create();
        IReadOnlyList<InventoryItem> items = store.Snapshot.Items;

        InventoryItem root = Assert.Single(items, item => item.GameAssetId == Workshop.RootAssetId);
        InventoryItem roomSlot = Child(items, Assert.Single(root.Slots));
        InventoryItem room = Child(items, Assert.Single(roomSlot.Slots));

        Assert.Equal((Workshop.RoomSlotAssetId, Workshop.RoomAssetId), (roomSlot.GameAssetId, room.GameAssetId));
        Assert.Equal(Workshop.StationSlots, room.Slots.Count);
        Assert.Equal(Workshop.StartingStations.Single(), Child(items, Assert.Single(Child(items, room.Slots[0]).Slots)).GameAssetId);
        Assert.All(room.Slots.Skip(1), slot => Assert.Empty(Child(items, slot).Slots));
    }

    [RealDataFact]
    public void The_room_shows_every_station_but_the_research_station()
    {
        Assert.Equal(s_shownStations, Workshop.StationOrder.Select(Name));
        Assert.Equal(Workshop.StationSlots, Workshop.StationOrder.Count);
        Assert.Equal("DA_Item_ChamberStation_ResearchStation_01", Name(Assert.Single(Workshop.Stations.Values.Distinct().Except(Workshop.StationOrder))));
    }

    [RealDataFact]
    public void A_saved_workshop_that_names_its_room_shows_its_stations_in_order_and_keeps_the_others()
    {
        InventoryStore store = Create();
        long[] stations = [.. Workshop.StationOrder.Reverse().Prepend(Unlisted).Select(station => Upgrades(station) is [{ } next, ..] ? next.NextItemGameAssetId : station)];
        string saved = $$"""{"roomAssetId":-159098122,"stations":[{{string.Join(',', stations.Select((station, slot) => $$"""{"assetId":{{station}},"slot":{{slot}}}"""))}}]}""";
        PlayerWorkshop workshop = JsonSerializer.Deserialize<PlayerWorkshop>(saved, InventoryStore.SerializationOptions)!;

        store.Import(store.Inventory with { Workshop = workshop }, store.Inventory.Revision);

        InventoryStore restarted = Create();
        Assert.Equal(8, stations.Length);
        Assert.Equal(stations.Select((station, slot) => new PlayerStation(station, slot)), restarted.Inventory.Workshop!.Stations);
        IReadOnlyList<InventoryItem> items = restarted.Snapshot.Items;
        Assert.Equal(stations.Skip(1).Reverse(), StationSlots(restarted).Select(slot => Child(items, Assert.Single(slot.Slots)).GameAssetId));
        Assert.DoesNotContain(items, item => item.GameAssetId == stations[0]);
    }

    [RealDataFact]
    public void Everything_an_offer_names_has_a_served_definition()
    {
        HashSet<long> served = [.. TestCatalog.Real.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions.Select(item => item.GameAssetId)];

        Assert.All(TestCatalog.Content.WorkshopOffers, offer => Assert.All(
            offer.RequiredItems.Select(required => required.ItemGameAssetId).Concat(Cost(offer).Select(price => price.GameAssetId))
                .Concat(offer.RewardPackage.RewardedItems.Select(reward => reward.GameAssetId)),
            asset => Assert.Contains(asset, served)));
        Assert.All(TestCatalog.Content.WorkshopOffers, offer => Assert.Equal(Cost(offer), offer.CostPackage.CostItems.Select(price => new ItemAssetAmount(price.GameAssetId, price.Amount))));
    }

    [RealDataFact]
    public void Every_workshop_offer_charges_its_cost_and_gives_its_rewards()
    {
        PlayerInventory start = Create().Inventory;
        foreach (OfferDescription offer in TestCatalog.Content.WorkshopOffers)
        {
            // The room does not show this station, so only a room without a station order sells it.
            InventoryCatalog catalog = offer.RewardPackage.RewardedItems.Any(reward => reward.GameAssetId == Unlisted) ? s_unordered.Value : TestCatalog.Real;
            long[] unlocks = [.. offer.RequiredItems.Select(required => required.ItemGameAssetId).Where(TestCatalog.Real.IsUnlock)];
            PlayerInventory before = Holding(start, Cost(offer), new PlayerWorkshop([]), unlocks);

            PlayerInventory after = Apply(before, new AcceptOffer(offer.OfferId, 1, [], []), $"{offer.OfferId} {offer.Title}", catalog);

            IReadOnlyList<InventoryItem> items = InventoryProjection.Create(catalog, TestDatabase.UserId, after).Snapshot.Items;
            Assert.All(offer.RewardPackage.RewardedItems.GroupBy(reward => reward.GameAssetId), reward => Assert.Equal(reward.Sum(item => item.Amount),
                items.Where(item => item.GameAssetId == reward.Key).Sum(item => item.Amount)));
            Assert.All(Cost(offer).Where(price => offer.RewardPackage.RewardedItems.All(reward => reward.GameAssetId != price.GameAssetId)),
                price => Assert.DoesNotContain(items, item => item.GameAssetId == price.GameAssetId));
        }
    }

    [RealDataFact]
    public void A_new_account_builds_each_station_in_its_own_place_whatever_slot_it_clicks()
    {
        InventoryStore store = Create();
        long[] built = [.. Workshop.StationOrder.Except(Workshop.StartingStations).Reverse()];
        foreach ((long station, int index) in built.Select((station, index) => (station, index)))
        {
            OfferDescription offer = Offer(station);
            Prepare(store, [.. Cost(offer), .. Cost(offer)], store.Inventory.Workshop!, []);
            // The first click is on the starting station's slot, the others on whatever slot comes next.
            ServiceReply reply = Build(store, offer, StationSlots(store)[index].InstanceId);

            InventoryItem slot = StationSlots(store)[Workshop.StationOrder.ToList().IndexOf(station)];
            AcceptBuildOfferResponse answer = Assert.IsType<AcceptBuildOfferResponse>(reply.Body);
            Assert.Equal(station, Assert.Single(answer.Changeset.Items.Created, item => item.InstanceId == answer.BuiltItem).GameAssetId);
            Assert.Equal([answer.BuiltItem], Assert.Single(answer.Changeset.Items.Updated, item => item.InstanceId == slot.InstanceId).Slots);
            Assert.Equal([answer.BuiltItem], slot.Slots);
            Assert.Equal("already_owned", Error(Build(store, offer, slot.InstanceId)));
        }

        InventoryStore restarted = Create();
        IReadOnlyList<InventoryItem> items = restarted.Snapshot.Items;
        Assert.Equal(Workshop.StationOrder, StationSlots(restarted).Select(slot => Child(items, Assert.Single(slot.Slots)).GameAssetId));
    }

    [RealDataFact]
    public void A_station_the_room_does_not_show_is_refused_without_charge()
    {
        InventoryStore store = Create();
        OfferDescription offer = Offer(Unlisted);
        Prepare(store, Cost(offer), store.Inventory.Workshop!, offer.RequiredItems.Select(required => required.ItemGameAssetId));
        string saved = _database.Value.InventoryJson;

        Assert.Equal("workshop_full", Error(Build(store, offer, StationSlots(store)[4].InstanceId)));

        Assert.Equal(saved, _database.Value.InventoryJson);
    }

    [RealDataFact]
    public void Without_a_station_order_a_station_is_built_in_the_clicked_slot_and_stays_there()
    {
        InventoryStore store = Create(s_unordered.Value);
        OfferDescription offer = StationOffer(store);
        Prepare(store, [.. Cost(offer), .. Cost(offer)], store.Inventory.Workshop!, []);
        InventoryItem slot = StationSlots(store)[4];

        ServiceReply reply = Build(store, offer, slot.InstanceId);

        AcceptBuildOfferResponse built = Assert.IsType<AcceptBuildOfferResponse>(reply.Body);
        InventoryItem station = Assert.Single(built.Changeset.Items.Created, item => item.InstanceId == built.BuiltItem);
        Assert.Equal(offer.RewardPackage.RewardedItems.Single().GameAssetId, station.GameAssetId);
        Assert.Equal([station.InstanceId], Assert.Single(built.Changeset.Items.Updated, item => item.InstanceId == slot.InstanceId).Slots);
        InventoryStore restarted = new(_database.Value.Store, TestDatabase.UserId, s_unordered.Value);
        Assert.Equal([station.InstanceId], StationSlots(restarted)[4].Slots);
        Assert.Equal("already_owned", Error(Build(store, offer, StationSlots(store)[5].InstanceId)));
    }

    [RealDataFact]
    public void Without_a_station_order_a_station_in_an_occupied_slot_is_refused_without_charge()
    {
        InventoryStore store = Create(s_unordered.Value);
        OfferDescription offer = StationOffer(store);
        Prepare(store, Cost(offer), store.Inventory.Workshop!, []);
        string saved = _database.Value.InventoryJson;

        Assert.Equal("invalid_inventory_move", Error(Build(store, offer, StationSlots(store)[0].InstanceId)));

        Assert.Equal(saved, _database.Value.InventoryJson);
    }

    [RealDataFact]
    public void Every_station_upgrades_to_its_last_level_and_keeps_its_identity_and_place()
    {
        foreach (long firstLevel in Workshop.Stations.Values.Distinct())
        {
            // The room does not show every station; one it does not show is upgraded in a room without a station order.
            int place = Workshop.StationOrder.ToList().IndexOf(firstLevel);
            InventoryStore store = Create(place < 0 ? s_unordered.Value : TestCatalog.Real);
            place = place < 0 ? 3 : place;
            long level = firstLevel;
            string id = "";
            while (true)
            {
                Prepare(store, Upgrades(level) is [{ } next, ..] ? Cost(next) : [], new PlayerWorkshop([new PlayerStation(level, 3)]),
                    Upgrades(level) is [{ } locked, ..] ? [.. locked.Requirements.ItemRequirements.Select(required => required.GameAssetId).Where(TestCatalog.Real.RecipeUnlocks.Contains)] : []);
                string station = Assert.Single(StationSlots(store)[place].Slots);
                Assert.True(id.Length == 0 || id == station);
                id = station;
                UpgradeInventoryItemRequest request = new(station, "", [], $"upgrade-{level}", 0);
                ServiceReply reply = InventoryStore.UpgradeReply(store.Commit(InventoryStore.UpgradeOperations(request), DateTimeOffset.UnixEpoch), station);
                if (Upgrades(level) is not [{ } step, ..])
                {
                    Assert.Equal("item_not_upgradable", Error(reply));
                    break;
                }

                level = Assert.IsType<UpgradeInventoryItemResponse>(reply.Body).UpgradedItem.GameAssetId;
                Assert.Equal(step.NextItemGameAssetId, level);
                Assert.Equal(new PlayerStation(level, 3), Assert.Single(store.Inventory.Workshop!.Stations));
            }
        }
    }

    [RealDataFact]
    public void Every_item_upgrade_keeps_the_item_its_condition_and_its_mods()
    {
        PlayerInventory start = Create().Inventory;
        foreach (ItemUpgradeRow row in TestCatalog.Content.ItemUpgrades.Values)
        {
            foreach (ItemUpgradeOption option in row.Upgrades)
            {
                long[] required = [.. (option.Requirements ?? []).Select(requirement => requirement.GameAssetId)];
                OwnedItem? mod = FirstMod(row.GameAssetId);
                OwnedItem item = Owned(row.GameAssetId, 1) with { Durability = Worn, Mods = mod is null ? null : [mod] };
                PlayerWorkshop workshop = new([.. required.Where(Workshop.IsStation).Select((station, slot) => new PlayerStation(station, slot))]);
                PlayerInventory before = With(Holding(start, option.Cost, workshop, required.Where(TestCatalog.Real.IsUnlock)), item);

                PlayerInventory after = Apply(before, new UpgradeItem(item.InstanceId, null, option.NextItemGameAssetId), $"{item.Type} into {option.NextItemGameAssetId}");

                OwnedItem upgraded = Assert.Single(after.Stash.Items, owned => owned.InstanceId == item.InstanceId);
                Assert.Equal((TestCatalog.Real.TechnicalName(option.NextItemGameAssetId), Worn), (upgraded.Type, upgraded.Durability));
                Assert.Equal(mod is null ? [] : [mod.InstanceId],
                    [.. (upgraded.Mods ?? []).Concat(after.Stash.Items.Where(other => other.InstanceId != item.InstanceId)).Select(owned => owned.InstanceId)]);
            }
        }
    }

    [RealDataFact]
    public void An_upgrade_needs_its_required_items_and_its_cost()
    {
        InventoryStore store = Create();
        (long asset, ItemUpgradeOption option) = TestCatalog.Content.ItemUpgrades.Values.SelectMany(row => row.Upgrades.Select(upgrade => (row.GameAssetId, upgrade)))
            .First(entry => entry.upgrade.Requirements?.Any(required => Workshop.IsStation(required.GameAssetId)) == true);
        Prepare(store, [.. option.Cost, new ItemAssetAmount(asset, 1)], new PlayerWorkshop([]), []);
        string id = store.Inventory.Stash.Items.Single(item => item.Type == TestCatalog.Real.TechnicalName(asset)).InstanceId;
        InventoryOperationsRequest upgrade = new([new UpgradeItem(id, null, 0)], "");

        Assert.Equal("upgrade_requirements_not_met", Error(store.Commit(upgrade, DateTimeOffset.UnixEpoch)));

        store.Import(store.Inventory with
        {
            Workshop = new PlayerWorkshop([new PlayerStation(option.Requirements!.Single().GameAssetId, 0)]),
            Stash = store.Inventory.Stash with { Items = [.. store.Inventory.Stash.Items.Where(item => item.InstanceId == id)] },
        }, store.Inventory.Revision);
        Assert.Equal("upgrade_cost_not_met", Error(store.Commit(upgrade, DateTimeOffset.UnixEpoch)));
    }

    [RealDataFact]
    public void Every_repair_restores_its_durability_up_to_the_maximum()
    {
        PlayerInventory start = Create().Inventory;
        foreach (ItemRepairRow row in TestCatalog.Content.ItemRepairs.Values)
        {
            OwnedItem item = Owned(row.GameAssetId, 1) with { Durability = Worn };
            PlayerInventory before = With(Holding(start, [.. row.Cost, .. row.Cost, .. row.Cost, .. row.Cost], start.Workshop!, []), item);

            PlayerInventory once = Apply(before, new RepairItem(item.InstanceId, 1, new UpgradePayment([])), item.Type);
            PlayerInventory whole = Apply(once, new RepairItem(item.InstanceId, 3, new UpgradePayment([])), item.Type);

            Assert.Equal(Math.Min(1.0, Worn + row.Durability), once.Stash.Items.Single(owned => owned.InstanceId == item.InstanceId).Durability, 6);
            Assert.Equal(1.0, Assert.Single(whole.Stash.Items).Durability, 6);
        }
    }

    [RealDataFact]
    public void A_repair_is_saved_and_an_undamaged_item_is_not_repaired()
    {
        InventoryStore store = Create();
        ItemRepairRow row = TestCatalog.Content.ItemRepairs.Values.First();
        OwnedItem item = Owned(row.GameAssetId, 1) with { Durability = 1.0 - (row.Durability / 2) };
        store.Import(With(Holding(store.Inventory, [.. row.Cost, .. row.Cost], store.Inventory.Workshop!, []), item), store.Inventory.Revision);
        InventoryOperationsRequest repair = new([new RepairItem(item.InstanceId, 1, null)], "");

        Assert.Equal(200, store.Commit(repair, DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(1.0, new InventoryStore(_database.Value.Store, TestDatabase.UserId, TestCatalog.Real).Inventory.Stash.Items.Single(owned => owned.InstanceId == item.InstanceId).Durability);
        Assert.Equal("item_not_repairable", Error(store.Commit(repair, DateTimeOffset.UnixEpoch)));
    }

    [RealDataFact]
    public void A_recipe_needs_its_blueprint_learned_and_a_blueprint_is_learned_once()
    {
        InventoryStore store = Create();
        OfferDescription recipe = TestCatalog.Content.WorkshopOffers.First(offer => offer.RequiredItems.Any(required => TestCatalog.Content.WorkshopOffers.Any(other => other.RewardPackage.RewardedItems.Any(reward => reward.GameAssetId == required.ItemGameAssetId && TestCatalog.Real.RecipeUnlocks.Contains(reward.GameAssetId)))));
        long unlock = recipe.RequiredItems.Single().ItemGameAssetId;
        OfferDescription learning = TestCatalog.Content.WorkshopOffers.First(offer => offer.RewardPackage.RewardedItems.Any(reward => reward.GameAssetId == unlock));
        Prepare(store, [.. Cost(recipe), .. Cost(learning), .. Cost(learning)], store.Inventory.Workshop!, []);
        OwnedItem blueprint = store.Inventory.Stash.Items.First(item => item.Type == TestCatalog.Real.TechnicalName(Cost(learning)[0].GameAssetId));
        InventoryItem chosen = store.Snapshot.Items.Single(item => item.InstanceId == blueprint.InstanceId);
        InventoryOperationsRequest craft = store.OfferOperations(new AcceptOfferRequest(recipe.OfferId, [], 1));
        InventoryOperationsRequest learn = store.OfferOperations(new AcceptOfferRequest(learning.OfferId, [chosen], 1));

        Assert.Equal("offer_requirements_not_met", Error(store.Commit(craft, DateTimeOffset.UnixEpoch)));
        InventoryOperationsResponse learned = Assert.IsType<InventoryOperationsResponse>(store.Commit(learn, DateTimeOffset.UnixEpoch).Body);
        Assert.Contains(blueprint.InstanceId, learned.Changeset.Items.Deleted);
        Assert.Contains(learned.Changeset.Items.Created, item => item.GameAssetId == unlock);
        Assert.Equal("already_owned", Error(store.Commit(store.OfferOperations(new AcceptOfferRequest(learning.OfferId, [], 1)), DateTimeOffset.UnixEpoch)));
        Assert.Equal(200, store.Commit(craft, DateTimeOffset.UnixEpoch).StatusCode);

        // The raid gets the recipe unlock too, and a restarted Host names it again.
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);
        Assert.Contains(unlock, reserved.RecipeUnlocks);
        Assert.True(InventorySnapshots.Same(reserved, new InventoryStore(_database.Value.Store, TestDatabase.UserId, TestCatalog.Real).Reserve(ticket)));
    }

    [RealDataFact]
    public void A_quick_craft_pays_with_what_the_same_batch_recycles()
    {
        InventoryStore store = Create();
        (long recycled, OfferDescription offer) = TestCatalog.Content.RecycleOutputs.SelectMany(row => TestCatalog.Content.WorkshopOffers
                .Where(offer => offer.RequiredItems.Count == 0 && TestCatalog.Real.CosmeticReward(offer.RewardPackage.RewardedItems[0].GameAssetId) is null && Cost(offer) is [var price]
                    && row.Value.Any(output => output.GameAssetId == price.GameAssetId && output.Amount >= price.Amount)).Select(offer => (row.Key, offer)))
            .First(entry => TestCatalog.Definitions.ByAsset.ContainsKey(entry.Key));
        Prepare(store, [new ItemAssetAmount(recycled, 1)], store.Inventory.Workshop!, []);
        string item = Assert.Single(store.Inventory.Stash.Items).InstanceId;

        ServiceReply reply = store.Commit(new InventoryOperationsRequest([new RecycleItem(item, 1), new AcceptOffer(offer.OfferId, 1, [], [])], "quick-craft"), DateTimeOffset.UnixEpoch);

        Assert.Equal(200, reply.StatusCode);
        Assert.Contains(store.Snapshot.Items, owned => owned.GameAssetId == offer.RewardPackage.RewardedItems[0].GameAssetId);
    }

    [RealDataFact]
    public void An_operator_gives_a_station_or_sets_its_level()
    {
        InventoryStore store = Create();
        long firstLevel = Workshop.Stations.First(station => station.Key == station.Value && Upgrades(station.Key).Count > 0).Key;
        long next = Upgrades(firstLevel)[0].NextItemGameAssetId;
        store.AddItem(Name(firstLevel), DateTimeOffset.UnixEpoch);
        store.AddItem(Name(next), DateTimeOffset.UnixEpoch);

        Assert.Equal([new PlayerStation(Workshop.StartingStations.Single(), 0), new PlayerStation(next, 1)], store.Inventory.Workshop!.Stations);
        Assert.Contains(Name(next), TestCatalog.Real.StationNames);
    }

    [Fact]
    public void The_repair_operation_decodes()
    {
        InventoryOperation? operation = JsonSerializer.Deserialize<InventoryOperation>(
            """{"discriminator":"repair","itemInstanceId":"weapon","times":2,"payment":{"items":[{"itemInstanceId":"parts","amount":3}]}}""", BackendJson.Options);

        RepairItem repair = Assert.IsType<RepairItem>(operation);
        Assert.Equal(("weapon", 2, new ItemAmountToConsume("parts", 3)), (repair.ItemInstanceId, repair.Times, Assert.Single(repair.Payment!.Items!)));
    }

    [Fact]
    public static void The_accept_offer_and_upgrade_operations_decode()
    {
        InventoryOperation? acceptOp = JsonSerializer.Deserialize<InventoryOperation>(
            """{"discriminator":"acceptOffer","offerId":42,"times":3,"payment":[{"itemInstanceId":"coins","amount":100}],"paymentByAmounts":[]}""", BackendJson.Options);
        AcceptOffer accept = Assert.IsType<AcceptOffer>(acceptOp);
        Assert.Equal((42L, 3L, new ItemAmountToConsume("coins", 100)), (accept.OfferId, accept.Times, Assert.Single(accept.Payment!)));

        InventoryOperation? upgradeOp = JsonSerializer.Deserialize<InventoryOperation>(
            """{"discriminator":"upgrade","itemInstanceId":"bench","payment":{"items":[{"itemInstanceId":"parts","amount":5}]},"targetItemGameAssetId":999}""", BackendJson.Options);
        UpgradeItem upgrade = Assert.IsType<UpgradeItem>(upgradeOp);
        Assert.Equal(("bench", 999L, new ItemAmountToConsume("parts", 5)), (upgrade.ItemInstanceId, upgrade.TargetItemGameAssetId, Assert.Single(upgrade.Payment!.Items!)));
    }

    [Fact]
    public static void Shipped_workshop_starting_stations_and_room_are_consistent()
    {
        WorkshopContent workshop = ShippedContent.Value.Workshop;

        Assert.NotEqual(0, workshop.RootAssetId);
        Assert.NotEqual(0, workshop.RoomSlotAssetId);
        Assert.NotEqual(0, workshop.RoomAssetId);
        Assert.True(workshop.StationSlots > 0);
        Assert.NotEmpty(workshop.StartingStations);
        Assert.All(workshop.StartingStations, station =>
        {
            Assert.True(workshop.IsStation(station));
            Assert.Contains(workshop.Definitions, definition => definition.GameAssetId == station);
        });
    }

    public void Dispose()
    {
        if (_database.IsValueCreated)
        {
            _database.Value.Dispose();
        }
    }

    private InventoryStore Create(InventoryCatalog? catalog = null)
    {
        InventoryStore store = new(_database.Value.Store, TestDatabase.UserId, catalog ?? TestCatalog.Real);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private static PlayerInventory With(PlayerInventory inventory, OwnedItem item) =>
        inventory with { Stash = inventory.Stash with { Items = [.. inventory.Stash.Items, item] } };

    // A mod for the first mod slot of an item that accepts one the player can hold; null when it has no such slot.
    private static OwnedItem? FirstMod(long asset) => TestCatalog.Definitions.ModSlots(asset)
        .Select((slot, index) => (TestCatalog.Definitions.ByAsset[slot].SlotConfig as SingleItemSlot)?.AllowedSlotAssetIds
            .Where(TestCatalog.Definitions.ByAsset.ContainsKey).Select(mod => Owned(mod, 1) with { Slot = index }).FirstOrDefault())
        .FirstOrDefault(mod => mod is not null);

    // An offer for a station the player does not own that needs no unlock.
    private static OfferDescription StationOffer(InventoryStore store) => TestCatalog.Content.WorkshopOffers.First(offer => offer.RequiredItems.Count == 0
        && Workshop.IsStation(offer.RewardPackage.RewardedItems[0].GameAssetId)
        && store.Inventory.Workshop!.Stations.All(station => station.AssetId != offer.RewardPackage.RewardedItems[0].GameAssetId));

    private static ServiceReply Build(InventoryStore store, OfferDescription offer, string slot) =>
        store.BuildReply(store.Commit(store.BuildOperations(new AcceptBuildOfferRequest(offer.OfferId, [], slot)), DateTimeOffset.UnixEpoch), offer.OfferId);

    private static InventoryItem[] StationSlots(InventoryStore store)
    {
        IReadOnlyList<InventoryItem> items = store.Snapshot.Items;
        return [.. items.Single(item => item.GameAssetId == Workshop.RoomAssetId).Slots.Select(slot => Child(items, slot))];
    }

    // The station the room does not show.
    private static long Unlisted => Workshop.Stations.Values.Distinct().Single(station => !Workshop.StationOrder.Contains(station));

    // The offer that builds a station.
    private static OfferDescription Offer(long station) => TestCatalog.Content.WorkshopOffers.Single(offer => offer.RewardPackage.RewardedItems[0].GameAssetId == station);

    private static string Name(long asset) => TestCatalog.Data.Items.All.Single(item => item.AssetId == asset).TechnicalName;

    private static InventoryCatalog CreateUnordered()
    {
        string directory = Directory.CreateTempSubdirectory("ares-workshop-").FullName;
        try
        {
            ShippedContent.CopyTo(directory);
            string file = Path.Combine(directory, AresContent.WorkshopFile);
            JsonObject workshop = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            Assert.True(workshop.Remove("stationOrder"));
            File.WriteAllText(file, workshop.ToJsonString());
            AresContent content = AresContent.Load(directory);
            return new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static InventoryItem Child(IReadOnlyList<InventoryItem> items, string id) => items.Single(item => item.InstanceId == id);
}
