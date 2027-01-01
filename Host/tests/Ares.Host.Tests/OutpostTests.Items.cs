using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <content>The player's items on the furniture: none is ever lost or there twice.</content>
public sealed partial class OutpostTests
{
    private const string Cable = "cable";
    private const string Parts = "parts";

    /// <summary>The ways a shelf with items on it leaves its place.</summary>
    public enum Ending
    {
        PutAway,
        TakenApart,
        ReplacedByFurniture,
        ReplacedByPurchase,
        PutAwayWithWhatItStandsOn,
    }

    [Fact]
    public void An_item_goes_on_furniture_and_back_and_is_there_after_signing_in_again()
    {
        InventoryStore store = Furnished();
        InventoryItem shelf = Item(store, TestOutpost.Shelf);
        string stash = StashSlot(store);

        InventoryOperationsResponse placed = Commit(store, new SetItemParents(Cable, [shelf.Slots[1]]));

        Assert.Empty(placed.Changeset.Items.Created);
        Assert.Empty(placed.Changeset.Items.Deleted);
        Assert.Contains(placed.Changeset.Items.Updated, item => item.InstanceId == shelf.Slots[1] && item.Slots.SequenceEqual([Cable]));
        Assert.Contains(placed.Changeset.Items.Updated, item => item.InstanceId == Cable);
        Assert.DoesNotContain(store.Inventory.Stash.Items, item => item.InstanceId == Cable);
        store = Reload(store.Catalog);
        Assert.Equal(10, Held(store, shelf, 1)?.Amount);
        AssertOwnsAll(store);

        Move(store, (Cable, stash));
        Assert.Null(Held(store, shelf, 1));
        Assert.Contains(store.Inventory.Stash.Items, item => item.InstanceId == Cable);
        AssertOwnsAll(store);

        // Clearing the decorations names no slot.
        Move(store, (Cable, shelf.Slots[0]), (Parts, shelf.Slots[1]));
        Move(store, (Cable, null), (Parts, null));
        Assert.Empty(store.Inventory.Outpost!.Items);
        AssertOwnsAll(Reload(store.Catalog));
    }

    [Fact]
    public void Items_on_furniture_are_swapped_split_and_stacked_and_only_go_where_they_fit()
    {
        InventoryStore store = Furnished();
        InventoryItem shelf = Item(store, TestOutpost.Shelf);
        InventoryItem hall = Item(store, TestOutpost.Hall);
        Move(store, (Cable, shelf.Slots[0]), (Parts, shelf.Slots[1]));

        Move(store, (Cable, shelf.Slots[1]), (Parts, shelf.Slots[0]));
        Assert.Equal((Parts, Cable), (Held(store, shelf, 0)?.InstanceId, Held(store, shelf, 1)?.InstanceId));
        Refused("invalid_inventory_move", store, new SetItemParents(Cable, [shelf.Slots[0]]));
        Refused("invalid_inventory_move", store, new SetItemParents(Cable, [hall.Slots[0]]));
        Move(store, (Parts, null));
        Refused("invalid_inventory_move", store, new MoveItemAmount(Cable, "half", 4));
        _ = Commit(store, new MoveItemAmount(Cable, "half", 4), new SetItemParents("half", [shelf.Slots[0]]));
        Assert.Equal((4L, 6L), (Held(store, shelf, 0)?.Amount, Held(store, shelf, 1)?.Amount));
        AssertOwnsAll(Reload(store.Catalog));

        _ = Commit(store, new MoveItemAmount(Cable, "half", 6));
        Assert.Equal((10L, null), (Held(store, shelf, 0)?.Amount, Held(store, shelf, 1)?.Amount));
        AssertOwnsAll(Reload(store.Catalog));

        string duck = Guid.NewGuid().ToString("D");
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [new OwnedItem(duck, ItemTechnicalNames.RubberDuck, 1, 1, 1, "tag", 0)] } }, store.Inventory.Revision);
        Refused("invalid_inventory_move", store, new SetItemParents(duck, [shelf.Slots[1]]));
    }

    [Theory]
    [InlineData(Ending.PutAway, false)]
    [InlineData(Ending.PutAway, true)]
    [InlineData(Ending.TakenApart, false)]
    [InlineData(Ending.TakenApart, true)]
    [InlineData(Ending.ReplacedByFurniture, false)]
    [InlineData(Ending.ReplacedByFurniture, true)]
    [InlineData(Ending.ReplacedByPurchase, false)]
    [InlineData(Ending.ReplacedByPurchase, true)]
    [InlineData(Ending.PutAwayWithWhatItStandsOn, false)]
    [InlineData(Ending.PutAwayWithWhatItStandsOn, true)]
    public void What_stands_on_a_piece_goes_back_to_the_stash_with_it_or_the_piece_stays(Ending ending, bool full)
    {
        InventoryStore store = Furnished();
        InventoryItem shelf = Item(store, TestOutpost.Shelf);
        InventoryItem hall = Item(store, TestOutpost.Hall);
        string table = Item(store, TestOutpost.Table).InstanceId;
        if (ending == Ending.PutAwayWithWhatItStandsOn)
        {
            Move(store, (shelf.InstanceId, Item(store, TestOutpost.Table).Slots[0]));
        }

        Move(store, (Cable, shelf.Slots[0]), (Parts, shelf.Slots[1]));
        if (full)
        {
            int taken = store.Catalog.StashCapacity(store.Inventory.Stash) - 1;
            store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [.. Enumerable.Range(0, taken).Select(_ => Wires(10))] } }, store.Inventory.Revision);
        }

        PlayerInventory before = store.Inventory;
        int status = store.Commit(new InventoryOperationsRequest([End()], null), s_now).StatusCode;

        store = Reload(store.Catalog);
        if (full)
        {
            // One slot is free and two are needed.
            Assert.Equal((400, before.Revision), (status, store.Inventory.Revision));
            Assert.Equal((Cable, Parts), (Held(store, shelf, 0)?.InstanceId, Held(store, shelf, 1)?.InstanceId));
            return;
        }

        Assert.Equal(200, status);
        Assert.Empty(store.Inventory.Outpost!.Items);
        Assert.Equal([Cable, Parts], store.Inventory.Stash.Items.Select(item => item.InstanceId).Intersect([Cable, Parts]).Order(StringComparer.Ordinal));
        Assert.Equal(ending != Ending.TakenApart, store.Snapshot.Items.Any(item => item.InstanceId == shelf.InstanceId));
        Assert.DoesNotContain(store.Inventory.Outpost.Places, place => place.HolderId == shelf.InstanceId);
        return;

        InventoryOperation End() => ending switch
        {
            Ending.PutAway => new SetItemParents(shelf.InstanceId, []),
            Ending.TakenApart => new RecycleItem(shelf.InstanceId, null),
            Ending.ReplacedByFurniture => new SetItemParents(table, [hall.Slots[1]]),
            Ending.ReplacedByPurchase => new AcceptOffer(MakeChair, 1, null, []) { SlotInstanceId = hall.Slots[1] },
            _ => new SetItemParents(table, []),
        };
    }

    [Fact]
    public void Items_stay_on_furniture_that_moves_and_go_onto_a_piece_in_the_batch_that_places_it()
    {
        InventoryStore store = Furnished();
        InventoryItem shelf = Item(store, TestOutpost.Shelf);
        InventoryItem hall = Item(store, TestOutpost.Hall);
        string table = Item(store, TestOutpost.Table).InstanceId;
        Move(store, (Cable, shelf.Slots[0]));
        Move(store, (shelf.InstanceId, hall.Slots[0]), (table, hall.Slots[1]));
        Assert.Equal(Cable, Held(Reload(store.Catalog), shelf, 0)?.InstanceId);

        Move(store, (shelf.InstanceId, null));
        Refused("invalid_inventory_move", store, new SetItemParents(Cable, [shelf.Slots[0]]));
        Move(store, (Cable, shelf.Slots[1]), (shelf.InstanceId, hall.Slots[0]));
        Assert.Equal(Cable, Held(Reload(store.Catalog), shelf, 1)?.InstanceId);
        AssertOwnsAll(store);
    }

    [Fact]
    public void A_repeated_request_moves_an_item_once()
    {
        InventoryStore store = Furnished();
        InventoryItem shelf = Item(store, TestOutpost.Shelf);
        InventoryOperationsRequest request = new([new MoveItemAmount(Cable, "half", 4), new SetItemParents("half", [shelf.Slots[0]])], "once");

        Assert.Equal(200, store.Commit(request, s_now).StatusCode);
        Assert.Equal(200, Reload(store.Catalog).Commit(request, s_now).StatusCode);

        Assert.Equal(4, Held(store, shelf, 0)?.Amount);
        AssertOwnsAll(store);
    }

    [Fact]
    public void A_purchase_takes_what_stands_on_furniture_last()
    {
        InventoryStore store = Furnished();
        InventoryItem shelf = Item(store, TestOutpost.Shelf);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [Wires(3), Wires(2) with { InstanceId = Cable }] } }, store.Inventory.Revision);
        Move(store, (Cable, shelf.Slots[0]));
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [Wires(6)] } }, store.Inventory.Revision);

        _ = Buy(store, MakeChair);
        Assert.Equal(2, Held(store, shelf, 0)?.Amount);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [Wires(3)] } }, store.Inventory.Revision);
        _ = Buy(store, MakeChair);

        Assert.Null(Held(Reload(store.Catalog), shelf, 0));
        Assert.Empty(store.Inventory.Outpost!.Items);
    }

    [Theory]
    [InlineData(RaidOutcomes.Lost)]
    [InlineData(RaidOutcomes.Returned)]
    public void A_raid_leaves_the_items_at_home(string outcome)
    {
        InventoryStore store = Furnished();
        InventoryItem shelf = Item(store, TestOutpost.Shelf);
        Move(store, (Cable, shelf.Slots[0]));
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket, now: s_now);
        Refused("inventory_reserved_for_raid", store, new SetItemParents(Cable, []));

        Assert.Equal(RaidSettlement.Saved, store.Settle(new RaidResult(ticket, TestDatabase.UserId, loadout.Revision, outcome, []), s_now));

        Assert.DoesNotContain(loadout.Items, item => item.InstanceId == Cable);
        Assert.Equal(Cable, Held(Reload(store.Catalog), shelf, 0)?.InstanceId);
        AssertOwnsAll(store);
    }

    [Fact]
    public void Items_on_furniture_the_content_no_longer_has_are_in_the_stash_even_a_full_one()
    {
        InventoryStore store = Furnished();
        InventoryItem shelf = Item(store, TestOutpost.Shelf);
        Move(store, (Cable, shelf.Slots[0]), (Parts, shelf.Slots[1]));
        int slots = store.Catalog.StashCapacity(store.Inventory.Stash);
        store.Import(store.Inventory with { Stash = store.Inventory.Stash with { Items = [.. Enumerable.Range(0, slots).Select(_ => Wires(1))] } }, store.Inventory.Revision);
        string directory = Path.Combine(_database.Directory, "content");
        foreach (string file in new[] { AresContent.OutpostFile, AresContent.RecyclingFile })
        {
            string path = Path.Combine(directory, file);
            File.WriteAllText(path, File.ReadAllText(path).Replace($"{TestOutpost.Shelf}", $"{TestOutpost.Shelf + 1000}", StringComparison.Ordinal));
        }

        store = Reload(SyntheticHost.CatalogOf(AresContent.Load(directory)));

        Assert.Empty(store.Inventory.Outpost!.Items);
        Assert.Equal(slots + 2, store.Inventory.Stash.Items.Count);
        Move(store, (Item(store, TestOutpost.Chair).InstanceId, Item(store, TestOutpost.Hall).Slots[1]));
        Assert.Equal(slots + 2, Reload(store.Catalog).Inventory.Stash.Items.Select(item => item.InstanceId).Distinct().Count());
    }

    [Fact]
    public void An_Outpost_saved_before_items_could_stand_in_it_has_none()
    {
        JsonObject saved = JsonSerializer.SerializeToNode(Furnished().Inventory.Outpost, InventoryStore.SerializationOptions)!.AsObject();
        Assert.True(saved.Remove("items"));

        PlayerOutpost outpost = saved.Deserialize<PlayerOutpost>(InventoryStore.SerializationOptions)!;

        Assert.Empty(outpost.Items);
        Assert.NotEmpty(outpost.Places);
    }

    [RealDataFact]
    public void Shipped_furniture_shows_the_items_its_slots_take_with_their_mods()
    {
        InventoryCatalog catalog = TestCatalog.Real;
        OutpostContent content = catalog.Outpost;
        long[] holders = [.. content.Definitions.Select(piece => piece.GameAssetId).Where(content.IsPiece).OrderByDescending(content.IsRoom)];
        long[] shelves = [.. content.Definitions.Where(piece => piece.ItemType == OutpostItemTypes.Furniture && Enumerable.Range(0, content.Slots(piece.GameAssetId).Count)
            .Any(slot => Shown(piece.GameAssetId, slot).Any())).Select(piece => piece.GameAssetId)];
        Assert.Equal(67, shelves.Length);
        foreach (long shelf in shelves)
        {
            InventoryStore store = Reload(catalog);
            (long Holder, int Slot) first = PlaceFor(shelf);
            (long Holder, int Slot)? below = content.IsRoom(first.Holder) ? null : PlaceFor(first.Holder);
            // In each slot the item with the most slots of its own.
            (int Slot, OwnedItem Item)[] items = [.. Enumerable.Range(0, content.Slots(shelf).Count).Where(slot => Shown(shelf, slot).Any())
                .Select(slot => (slot, Wires(1) with { Type = catalog.TechnicalName(Shown(shelf, slot).MaxBy(asset => catalog.Items.ModSlots(asset).Count)) }))];
            store.Import(store.Inventory with
            {
                Outpost = new PlayerOutpost(
                    [new OutpostPiece("holder", first.Holder), new OutpostPiece("shelf", shelf), .. below is { } room ? [new OutpostPiece("room", room.Holder)] : Array.Empty<OutpostPiece>()],
                    [new OutpostPlace("shelf", "holder", first.Slot), .. below is { } place ? [new OutpostPlace("holder", "room", place.Slot)] : Array.Empty<OutpostPlace>()], 1),
                Stash = store.Inventory.Stash with { Items = [.. items.Select(item => item.Item)] },
            }, store.Inventory.Revision);

            InventoryItem holder = store.Snapshot.Items.Single(item => item.InstanceId == "shelf");
            Move(store, [.. items.Select(item => (item.Item.InstanceId, (string?)holder.Slots[item.Slot]))]);

            Assert.Empty(store.Inventory.Stash.Items);
            foreach ((int slot, OwnedItem item) in items)
            {
                InventoryItem shown = Held(store, holder, slot)!;
                Assert.Equal(item.InstanceId, shown.InstanceId);
                Assert.Equal(catalog.Items.ModSlots(shown.GameAssetId).Count + (catalog.Items.SkinSlot(shown.GameAssetId) is null ? 0 : 1), shown.Slots.Count);
            }
        }

        return;

        // A slot for a piece, in a room if one takes it.
        (long Holder, int Slot) PlaceFor(long piece) => holders.SelectMany(holder => Enumerable.Range(0, content.Slots(holder).Count).Select(slot => (holder, slot)))
            .First(place => content.Allows(place.holder, place.slot, piece));

        // The items a slot takes that are no pieces of the Outpost.
        IEnumerable<long> Shown(long piece, int slot) => catalog.Items.AssetIds.Values.Where(asset => !content.IsPiece(asset) && content.Allows(piece, slot, asset));
    }

    [RealDataFact]
    public void A_weapon_on_a_rack_keeps_its_mod_and_gives_it_back()
    {
        InventoryCatalog catalog = TestCatalog.Real;
        OutpostContent content = catalog.Outpost;
        long weapon = catalog.AssetId(ItemTechnicalNames.FerroI);
        (long Piece, int Slot)[] slots = [.. content.Definitions.Select(piece => piece.GameAssetId).Where(content.IsPiece).SelectMany(piece => Enumerable.Range(0, content.Slots(piece).Count).Select(slot => (piece, slot)))];
        (long Rack, int Slot) stand = slots.First(rack => content.Allows(rack.Piece, rack.Slot, weapon) && slots.Any(room => content.IsRoom(room.Piece) && content.Allows(room.Piece, room.Slot, rack.Piece)));
        (long Room, int Place) below = slots.First(room => content.IsRoom(room.Piece) && content.Allows(room.Piece, room.Slot, stand.Rack));
        long mod = ((SingleItemSlot)catalog.ByAsset[catalog.Items.ModSlots(weapon)[0]].SlotConfig!).AllowedSlotAssetIds[0];
        InventoryStore store = Reload(catalog);
        store.Import(store.Inventory with
        {
            Outpost = new PlayerOutpost([new OutpostPiece("room", below.Room), new OutpostPiece("rack", stand.Rack)], [new OutpostPlace("rack", "room", below.Place)], 1),
            Stash = store.Inventory.Stash with { Items = [] },
        }, store.Inventory.Revision);
        store.AddItem(ItemTechnicalNames.FerroI, s_now, 1, [catalog.TechnicalName(mod)]);
        string gun = Assert.Single(store.Inventory.Stash.Items).InstanceId;
        string slotId = store.Snapshot.Items.Single(item => item.InstanceId == "rack").Slots[stand.Slot];
        string stash = store.Snapshot.Items.First(item => item.Slots.Contains(gun)).InstanceId;

        Move(store, (gun, slotId));
        InventoryItem shown = store.Snapshot.Items.Single(item => item.InstanceId == gun);
        string installed = Held(store, shown, 0)!.InstanceId;

        Move(store, (installed, stash));
        Assert.Null(Held(store, shown, 0));
        Assert.Equal(installed, Assert.Single(store.Inventory.Stash.Items).InstanceId);
        Move(store, (installed, shown.Slots[0]));
        Assert.Empty(store.Inventory.Stash.Items);
        Assert.Equal(installed, Held(Reload(catalog), shown, 0)?.InstanceId);

        Move(store, ("rack", null));
        Assert.Equal((gun, installed), (Assert.Single(store.Inventory.Stash.Items).InstanceId, Held(store, shown, 0)?.InstanceId));
        Move(store, ("rack", store.Snapshot.Items.Single(item => item.InstanceId == "room").Slots[below.Place]), (gun, slotId));
        _ = Commit(store, new ScrapItem(gun, null));
        Assert.Equal(installed, Assert.Single(store.Inventory.Stash.Items).InstanceId);
        Assert.Equal(["rack"], store.Inventory.Outpost!.Places.Select(place => place.InstanceId));
    }

    // A player with a shelf in the second slot of the hall, and cable and metal parts in the stash.
    private InventoryStore Furnished()
    {
        InventoryStore store = Moved(0);
        PlayerOutpost outpost = store.Inventory.Outpost!;
        string shelf = Guid.NewGuid().ToString("D");
        store.Import(store.Inventory with
        {
            Outpost = outpost with { Pieces = [.. outpost.Pieces, new OutpostPiece(shelf, TestOutpost.Shelf)], Places = [.. outpost.Places, new OutpostPlace(shelf, Item(store, TestOutpost.Hall).InstanceId, 1)] },
            Stash = store.Inventory.Stash with { Items = [Wires(10) with { InstanceId = Cable }, Wires(1) with { InstanceId = Parts, Type = ItemTechnicalNames.MetalParts }] },
        }, store.Inventory.Revision);
        return store;
    }

    private static OwnedItem Wires(long quantity) =>
        new(Guid.NewGuid().ToString("D"), ItemTechnicalNames.Wires, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "tag", 0);

    private static string StashSlot(InventoryStore store) => store.Snapshot.Items.First(item => item.Slots.Contains(Cable)).InstanceId;

    // Everything Furnished gave is still there, once, and the client sees each item in one slot.
    private static void AssertOwnsAll(InventoryStore store)
    {
        OwnedItem[] owned = [.. store.Inventory.Stash.Items, .. store.Inventory.Outpost!.Items];
        Assert.Equal((10L, 1L), (owned.Where(item => item.Type == ItemTechnicalNames.Wires).Sum(item => item.Quantity), owned.Where(item => item.Type == ItemTechnicalNames.MetalParts).Sum(item => item.Quantity)));
        Assert.Equal(owned.Select(item => item.InstanceId).Order(StringComparer.Ordinal),
            store.Snapshot.Items.SelectMany(item => item.Slots).Where(id => owned.Any(item => item.InstanceId == id)).Order(StringComparer.Ordinal));
    }

    private static InventoryOperationsResponse Commit(InventoryStore store, params IReadOnlyList<InventoryOperation> operations) =>
        Assert.IsType<InventoryOperationsResponse>(store.Commit(new InventoryOperationsRequest(operations, null), s_now).Body);
}
