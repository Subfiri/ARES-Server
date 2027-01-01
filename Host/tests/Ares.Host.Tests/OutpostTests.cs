using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>The Outpost: moving in, furniture and stations in their slots, and more rooms.</summary>
public sealed partial class OutpostTests : IDisposable
{
    private const long Ticket = 4_200_001;
    private const long BuildAttic = 4_200_010;
    private const long MakeChair = 4_200_011;

    private static readonly DateTimeOffset s_now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void Moving_in_takes_the_workshop_and_brings_the_first_room_with_what_stands_in_it()
    {
        InventoryStore store = Create();
        long root = store.Catalog.Workshop.RootAssetId;
        InventoryItem station = Item(store, store.Catalog.Workshop.StartingStations[0]);
        Assert.Contains(store.Snapshot.Items, item => item.GameAssetId == root);
        Assert.Contains(store.Snapshot.Items, item => item.GameAssetId == TestOutpost.Seller);

        InventoryOperationsResponse moved = Buy(store, TestOutpost.MoveIn);

        Assert.DoesNotContain(store.Snapshot.Items, item => item.GameAssetId == root);
        Assert.Contains(moved.Changeset.Items.Deleted, id => moved.Changeset.Items.Created.All(item => item.InstanceId != id));
        Assert.Equal(TestOutpost.Table, Held(store, Item(store, TestOutpost.Hall), 0)?.GameAssetId);
        Assert.Equal(TestOutpost.Chair, Held(store, Item(store, TestOutpost.Table), 0)?.GameAssetId);
        Assert.Equal((1, 1L), (store.Levels[^1].CurrentLevel, store.Levels[^1].CurrentXp));
        Assert.Contains(Ticket, store.Inventory.Unlocks);
        // The station keeps its identity and stands nowhere until the client says where.
        Assert.Contains(store.Snapshot.Items, item => item.InstanceId == station.InstanceId);
        Assert.DoesNotContain(store.Snapshot.Items, item => item.Slots.Contains(station.InstanceId));
        Refused("already_owned", store, new AcceptOffer(TestOutpost.MoveIn, 1, null, []));
        Assert.Equal(store.Snapshot.Items.Count, Reload(store.Catalog).Snapshot.Items.Count);
    }

    [Fact]
    public void Stations_Scrappy_and_furniture_are_placed_swapped_and_put_away()
    {
        InventoryStore store = Create();
        _ = Buy(store, TestOutpost.MoveIn);
        InventoryItem hall = Item(store, TestOutpost.Hall);
        string table = Item(store, TestOutpost.Table).InstanceId;
        string chair = Item(store, TestOutpost.Chair).InstanceId;
        string station = Item(store, store.Catalog.Workshop.StartingStations[0]).InstanceId;
        string scrappy = InventoryProjection.ScrappyInstanceId(TestDatabase.UserId);

        Move(store, (station, hall.Slots[1]));
        Move(store, (station, hall.Slots[0]), (table, hall.Slots[1]));
        Assert.Equal((station, table), (Held(store, hall, 0)?.InstanceId, Held(store, hall, 1)?.InstanceId));
        Assert.Equal(chair, Held(store, Item(store, TestOutpost.Table), 0)?.InstanceId);

        // Scrappy takes the table's place, which is stored with the chair on it.
        Move(store, (scrappy, hall.Slots[1]));
        Assert.Equal(scrappy, Held(store, hall, 1)?.InstanceId);
        Assert.DoesNotContain(store.Snapshot.Items, item => item.Slots.Contains(table));
        Move(store, (scrappy, null), (chair, hall.Slots[1]));
        Assert.Equal(chair, Held(Reload(store.Catalog), hall, 1)?.InstanceId);

        InventoryItem holder = Item(store, TestOutpost.Table);
        Refused("invalid_inventory_move", store, new SetItemParents(table, [holder.Slots[0]]));
        Refused("invalid_inventory_move", store, new SetItemParents(chair, [hall.Slots[2]]));
        Refused("invalid_inventory_move", store, new SetItemParents(hall.InstanceId, []));
        Refused("invalid_inventory_move", store, new SetItemParents(store.Snapshot.Items.First(item => item.GameAssetId == SyntheticHost.Asset(ItemTechnicalNames.Wires)).InstanceId, []));
        Refused("invalid_inventory_move", store, new SetItemParents(Guid.NewGuid().ToString("D"), [hall.Slots[0]]));
    }

    [Fact]
    public void Furniture_the_content_no_longer_has_leaves_its_slot_empty()
    {
        InventoryStore store = Create();
        _ = Buy(store, TestOutpost.MoveIn);
        string chair = Item(store, TestOutpost.Chair).InstanceId;

        // Another table takes the place of the one that stands in the hall, with the chair on it.
        string directory = Path.Combine(_database.Directory, "content");
        foreach (string file in new[] { AresContent.OutpostFile, AresContent.RecyclingFile })
        {
            string path = Path.Combine(directory, file);
            File.WriteAllText(path, File.ReadAllText(path).Replace($"{TestOutpost.Table}", $"{TestOutpost.Table + 1000}", StringComparison.Ordinal));
        }

        store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        InventoryItem hall = Item(store, TestOutpost.Hall);
        Assert.Null(Held(store, hall, 0));
        Assert.DoesNotContain(store.Snapshot.Items, item => item.Slots.Contains(chair));

        Move(store, (chair, hall.Slots[0]));
        Assert.Equal(chair, Held(store, hall, 0)?.InstanceId);
    }

    [Fact]
    public void A_station_level_the_content_no_longer_has_leaves_its_slot_empty_until_it_is_back()
    {
        InventoryStore store = Create();
        _ = Buy(store, TestOutpost.MoveIn);
        long level = store.Catalog.Workshop.StartingStations[0];
        string station = Item(store, level).InstanceId;
        InventoryItem hall = Item(store, TestOutpost.Hall);
        Move(store, (station, hall.Slots[1]));
        string saved = _database.InventoryJson;
        string unknown = saved.Replace($"\"assetId\" : {level},", "\"assetId\" : 123456789,", StringComparison.Ordinal);
        Assert.NotEqual(saved, unknown);
        _database.ReplaceInventory(unknown);

        store = Reload(store.Catalog);
        Assert.Null(Held(store, hall, 1));
        Assert.Equal(123456789, Assert.Single(store.Inventory.SetAside!.Stations).AssetId);

        store.AddItem(ItemTechnicalNames.Wires, DateTimeOffset.UnixEpoch);
        _database.ReplaceInventory(_database.InventoryJson.Replace("\"assetId\" : 123456789,", $"\"assetId\" : {level},", StringComparison.Ordinal));
        store = Reload(store.Catalog);
        Assert.Equal(station, Held(store, hall, 1)?.InstanceId);
        Assert.Null(store.Inventory.SetAside);
    }

    [Fact]
    public void A_room_is_built_at_a_door_with_its_ticket_and_reaches_the_next_level()
    {
        InventoryStore store = Create();
        Refused("offer_requirements_not_met", store, new AcceptOffer(BuildAttic, 1, null, []));
        _ = Buy(store, TestOutpost.MoveIn);
        InventoryItem hall = Item(store, TestOutpost.Hall);
        Refused("invalid_inventory_move", store, new AcceptOffer(BuildAttic, 1, null, []));
        Refused("invalid_inventory_move", store, new AcceptOffer(BuildAttic, 1, null, []) { SlotInstanceId = hall.Slots[1] });

        ServiceReply reply = store.BuildReply(store.Commit(store.BuildOperations(new AcceptBuildOfferRequest(BuildAttic, null, hall.Slots[2])), s_now), BuildAttic);

        AcceptBuildOfferResponse built = Assert.IsType<AcceptBuildOfferResponse>(reply.Body);
        Assert.Equal(Item(store, TestOutpost.Attic).InstanceId, Held(store, hall, 2)?.InstanceId);
        Assert.Contains(Item(store, TestOutpost.Attic).InstanceId, JsonSerializer.Serialize(built), StringComparison.Ordinal);
        Assert.Equal((2, 2L), (store.Levels[^1].CurrentLevel, store.Levels[^1].CurrentXp));
        Assert.DoesNotContain(Ticket, store.Inventory.Unlocks);
        Assert.Equal(15, Wires(store));
        Refused("offer_requirements_not_met", store, new AcceptOffer(BuildAttic, 1, null, []) { SlotInstanceId = hall.Slots[2] });
        Refused("invalid_inventory_move", store, new SetItemParents(Item(store, TestOutpost.Attic).InstanceId, []));
    }

    [Fact]
    public void Furniture_is_made_for_a_slot_or_storage_and_taken_apart()
    {
        InventoryStore store = Create();
        _ = Buy(store, TestOutpost.MoveIn);
        InventoryItem hall = Item(store, TestOutpost.Hall);

        _ = Buy(store, MakeChair, hall.Slots[1]);
        _ = Buy(store, MakeChair);
        Assert.Equal(TestOutpost.Chair, Held(store, hall, 1)?.GameAssetId);
        Assert.Equal((3, 10L), (store.Snapshot.Items.Count(item => item.GameAssetId == TestOutpost.Chair), Wires(store)));

        string table = Item(store, TestOutpost.Table).InstanceId;
        _ = Assert.IsType<InventoryOperationsResponse>(store.Commit(new InventoryOperationsRequest([new RecycleItem(table, null)], null), s_now).Body);
        Assert.DoesNotContain(store.Snapshot.Items, item => item.InstanceId == table);
        Assert.Null(Held(store, hall, 0));
        Assert.Equal((3, 12L), (store.Snapshot.Items.Count(item => item.GameAssetId == TestOutpost.Chair), Wires(store)));
        Refused("item_not_recyclable", store, new RecycleItem(hall.InstanceId, null));
    }

    [Fact]
    public void Storage_holds_six_pieces_and_refuses_one_more_without_losing_it()
    {
        InventoryStore store = Moved(0);
        InventoryItem hall = Item(store, TestOutpost.Hall);
        string table = Item(store, TestOutpost.Table).InstanceId;
        string station = Item(store, store.Catalog.Workshop.StartingStations[0]).InstanceId;
        string scrappy = InventoryProjection.ScrappyInstanceId(TestDatabase.UserId);

        // The station is stored too, Scrappy does not count, and neither does the chair on the table.
        Move(store, (station, hall.Slots[1]));
        Move(store, (station, null));
        Move(store, (scrappy, hall.Slots[1]));
        Move(store, (scrappy, null));
        for (int chair = 0; chair < 5; chair++)
        {
            _ = Buy(store, MakeChair);
        }

        PlayerInventory full = store.Inventory;
        Refused("too_many_stored_pieces", store, new AcceptOffer(MakeChair, 1, null, []));
        Refused("too_many_stored_pieces", store, new SetItemParents(table, []));
        Refused("too_many_stored_pieces", store, new AcceptOffer(MakeChair, 1, null, []) { SlotInstanceId = hall.Slots[0] });
        Assert.Equal(full.Revision, store.Inventory.Revision);
        Assert.Equal(table, Held(store, hall, 0)?.InstanceId);

        // One that comes out makes room for one.
        Move(store, (station, hall.Slots[0]));
        Move(store, (table, hall.Slots[1]));
        Refused("too_many_stored_pieces", store, new SetItemParents(table, []), new SetItemParents(station, []));
        Move(store, (table, null));
        Assert.Equal(station, Held(store, hall, 0)?.InstanceId);
    }

    [Fact]
    public void Who_stored_more_pieces_than_fit_keeps_them_and_can_place_but_not_add_any()
    {
        InventoryStore store = Moved(8);
        InventoryItem hall = Item(store, TestOutpost.Hall);
        string table = Item(store, TestOutpost.Table).InstanceId;
        string placed = Item(store, TestOutpost.Chair).InstanceId;
        string stored = store.Inventory.Outpost!.Pieces[^1].InstanceId;

        Assert.Equal(9, Reload(store.Catalog).Snapshot.Items.Count(item => item.GameAssetId == TestOutpost.Chair));
        Move(store, (stored, hall.Slots[1]));
        // Taking the table apart would store the chair on it.
        Refused("too_many_stored_pieces", store, new RecycleItem(table, null));
        Move(store, (stored, Item(store, TestOutpost.Table).Slots[0]), (placed, hall.Slots[1]));

        Assert.Equal((stored, placed), (Held(store, Item(store, TestOutpost.Table), 0)?.InstanceId, Held(store, hall, 1)?.InstanceId));
    }

    [RealDataFact]
    public void Moving_in_and_the_Research_Station_unlock_the_texts_of_the_Outpost()
    {
        const int OfMovingIn = 261548620;
        const int OfTheStation = 730457713;
        InventoryStore store = Reload(TestCatalog.Real);
        InventoryCatalog catalog = store.Catalog;
        Assert.Equal((false, false), Unlocked());

        Assert.Null(store.FinishProject(catalog.ProjectBook.Definition(catalog.Outpost.Project)!, s_now));
        _ = Buy(store, catalog.Outpost.MoveIn.OfferId);
        Assert.Equal((true, false), Unlocked());

        OfferDescription station = ShippedContent.Value.WorkshopOffers.Single(offer => offer.RewardPackage.RewardedItems.Any(reward => reward.GameAssetId == 117037428));
        Pay(store, station);
        _ = Buy(store, station.OfferId);
        Assert.Equal((true, true), Unlocked());

        // Whoever did all that before the texts counted has them from the next sign-in on, also with the station at a higher level.
        PlayerStation[] stations = [.. store.Inventory.Workshop!.Stations.Select(built => built.AssetId == 117037428 ? built with { AssetId = catalog.Upgrades(built.AssetId)[0].NextItemGameAssetId } : built)];
        store.Import(store.Inventory with { CodexTexts = [], Workshop = new PlayerWorkshop(stations) }, store.Inventory.Revision);
        store = Reload(catalog);
        Assert.Equal((true, true), Unlocked());
        return;

        (bool MovedIn, bool Station) Unlocked()
        {
            HashSet<long> texts = [.. store.CodexEntries().Entries.Where(text => text.Unlocked).Select(text => text.EntryAssetId)];
            return (texts.Contains(OfMovingIn), texts.Contains(OfTheStation));
        }
    }

    [RealDataFact]
    public void The_shipped_Outpost_opens_with_its_project_and_can_be_built_and_furnished_whole()
    {
        InventoryStore store = Reload(TestCatalog.Real);
        InventoryCatalog catalog = store.Catalog;
        OutpostContent content = catalog.Outpost;
        Refused("offer_requirements_not_met", store, new AcceptOffer(content.MoveIn.OfferId, 1, null, []));
        Assert.Null(store.FinishProject(catalog.ProjectBook.Definition(content.Project)!, s_now));
        _ = Buy(store, content.MoveIn.OfferId);
        Assert.Equal(17, store.Inventory.Outpost!.Places.Count);

        // The client places every station by itself after that.
        store.Import(store.Inventory with { Workshop = new PlayerWorkshop([.. catalog.Workshop.Stations.Values.Distinct().Select((station, slot) => new PlayerStation(station, slot))]) }, store.Inventory.Revision);
        foreach (PlayerStation station in store.Inventory.Workshop!.Stations)
        {
            Move(store, (Item(store, station.AssetId).InstanceId, Free(station.AssetId)));
        }

        foreach (OutpostLevel level in content.Levels.Skip(1))
        {
            OfferDescription room = ShippedContent.Value.OutpostOffers.First(offer => offer.RequiredItems.Any(required => store.Inventory.Unlocks.Contains(required.ItemGameAssetId))
                && offer.RewardPackage.RewardedItems.Any(reward => content.IsRoom(reward.GameAssetId)));
            Pay(store, room);
            _ = Buy(store, room.OfferId, Free(room.RewardPackage.RewardedItems.First(reward => content.IsRoom(reward.GameAssetId)).GameAssetId));
            Assert.Equal(level.Rooms, store.Inventory.Outpost!.Rooms);
        }

        Assert.All(content.Levels.SelectMany(level => level.Rewards).Where(reward => ShippedContent.Value.OutpostOffers.All(offer => offer.RequiredItems.All(required => required.ItemGameAssetId != reward))),
            reward => Assert.Contains(reward, store.Inventory.Unlocks));
        foreach (OfferDescription offer in ShippedContent.Value.OutpostOffers.Where(offer => offer.RewardPackage.RewardedItems.All(reward => !content.IsRoom(reward.GameAssetId))))
        {
            store.Import(store.Inventory with { Unlocks = [.. store.Inventory.Unlocks.Union(offer.RequiredItems.Select(item => item.ItemGameAssetId).Where(catalog.IsUnlock)).Except(offer.RewardPackage.RewardedItems.Select(item => item.GameAssetId))] }, store.Inventory.Revision);
            Pay(store, offer);
            _ = Buy(store, offer.OfferId);
            // So many pieces fit into no storage.
            PlayerOutpost outpost = store.Inventory.Outpost!;
            store.Import(store.Inventory with { Outpost = outpost with { Pieces = [.. outpost.Pieces.Where(piece => content.IsRoom(piece.AssetId) || outpost.Places.Any(place => place.InstanceId == piece.InstanceId))] } }, store.Inventory.Revision);
        }

        return;

        // A free slot of a room for something.
        string Free(long asset) => store.Inventory.Outpost!.Pieces.Where(piece => content.IsRoom(piece.AssetId))
            .SelectMany(piece => Enumerable.Range(0, content.Slots(piece.AssetId).Count).Where(slot => content.Allows(piece.AssetId, slot, asset)
                && store.Inventory.Outpost.Places.All(place => place.HolderId != piece.InstanceId || place.Slot != slot)).Select(slot => store.Snapshot.Items.Single(item => item.InstanceId == piece.InstanceId).Slots[slot])).First();
    }

    // Empties the stash and the wallet, and puts in what an offer costs.
    private static void Pay(InventoryStore store, OfferDescription offer)
    {
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [] }, Wallet = [] }, store.Inventory.Revision);
        foreach (ItemAssetAmount price in ((ItemAmountsOfferCost)offer.Cost).ItemAmounts.Where(price => !store.Catalog.IsUnlock(price.GameAssetId)))
        {
            long stack = store.Catalog.ByAsset[price.GameAssetId].MaxAmount;
            for (long left = price.Amount; left > 0; left -= stack)
            {
                store.AddItem(store.Catalog.TechnicalName(price.GameAssetId), s_now, Math.Min(left, stack));
            }
        }
    }

    private static InventoryItem Item(InventoryStore store, long asset) => store.Snapshot.Items.First(item => item.GameAssetId == asset);

    private static InventoryItem? Held(InventoryStore store, InventoryItem holder, int slot)
    {
        InventoryItem node = store.Snapshot.Items.Single(item => item.InstanceId == holder.Slots[slot]);
        return node.Slots is [var held] ? store.Snapshot.Items.Single(item => item.InstanceId == held) : null;
    }

    private static long Wires(InventoryStore store) => store.Inventory.Stash.Items.Where(item => item.Type == ItemTechnicalNames.Wires).Sum(item => item.Quantity);

    private static InventoryOperationsResponse Buy(InventoryStore store, long offer, string? slot = null) =>
        Assert.IsType<InventoryOperationsResponse>(store.Commit(new InventoryOperationsRequest([new AcceptOffer(offer, 1, null, []) { SlotInstanceId = slot }], null), s_now).Body);

    private static void Move(InventoryStore store, params IReadOnlyList<(string Item, string? Slot)> moves) =>
        Assert.IsType<InventoryOperationsResponse>(store.Commit(new InventoryOperationsRequest([.. moves.Select(move => new SetItemParents(move.Item, move.Slot is null ? [] : [move.Slot]))], null), s_now).Body);

    private static void Refused(string error, InventoryStore store, params IReadOnlyList<InventoryOperation> operations) =>
        Assert.Equal(error, Assert.IsType<ErrorResponse>(store.Commit(new InventoryOperationsRequest(operations, null), s_now).Body).Error);

    // A player who moved in, with that many chairs in storage.
    private InventoryStore Moved(int chairs)
    {
        InventoryStore store = Create();
        _ = Buy(store, TestOutpost.MoveIn);
        PlayerOutpost outpost = store.Inventory.Outpost!;
        store.Import(store.Inventory with
        {
            Outpost = outpost with { Pieces = [.. outpost.Pieces, .. Enumerable.Range(0, chairs).Select(_ => new OutpostPiece(Guid.NewGuid().ToString("D"), TestOutpost.Chair))] },
            Stash = store.Inventory.Stash with
            {
                Items = [.. Enumerable.Range(0, 3).Select(_ => new OwnedItem(Guid.NewGuid().ToString("D"), ItemTechnicalNames.Wires, 10, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0))],
            },
        }, store.Inventory.Revision);
        return store;
    }

    private InventoryStore Create()
    {
        string directory = Path.Combine(_database.Directory, "content");
        AresContent plain = SyntheticHost.Content(directory);
        long wires = SyntheticHost.Asset(ItemTechnicalNames.Wires);
        File.WriteAllText(Path.Combine(directory, AresContent.RecipeUnlocksFile), JsonSerializer.Serialize(new[] { new ItemDescription(Ticket, "OnlineItem", 1, Stackable: false, Unique: true, [], []) }));
        string recycling = Path.Combine(directory, AresContent.RecyclingFile);
        File.WriteAllText(recycling, JsonSerializer.Serialize(JsonSerializer.Deserialize<List<object>>(File.ReadAllText(recycling))!
            .Concat(new[] { TestOutpost.Table, TestOutpost.Shelf }.Select(piece => new { gameAssetId = piece, outputs = new[] { new ItemAssetAmount(wires, 2) } }))));
        TestOutpost.Write(directory, [.. plain.Workshop.Stations.Keys, .. plain.Scrappy.Levels],
            levels: [new OutpostLevel(1, [Ticket]), new OutpostLevel(2, [])], offers:
            [
                new
                {
                    offerId = BuildAttic, title = "Attic", orderIndex = 0, cost = new[] { new ItemAssetAmount(Ticket, 1), new ItemAssetAmount(wires, 5) },
                    rewards = new[] { new ItemAssetAmount(TestOutpost.Attic, 1), new ItemAssetAmount(TestOutpost.Rooms, 1) }, requiredItems = new[] { new ItemAssetAmount(Ticket, 1) },
                },
                new { offerId = MakeChair, title = "Chair", orderIndex = 1, cost = new[] { new ItemAssetAmount(wires, 5) }, rewards = new[] { new ItemAssetAmount(TestOutpost.Chair, 1) } },
            ], displayed: [wires, SyntheticHost.Asset(ItemTechnicalNames.MetalParts)]);
        InventoryStore store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));
        store.Import(store.Inventory with
        {
            Stash = store.Inventory.Stash with
            {
                Items = [new OwnedItem(Guid.NewGuid().ToString("D"), ItemTechnicalNames.Wires, 20, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0)],
            },
        }, store.Inventory.Revision);
        return store;
    }

    private InventoryStore Reload(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }
}
