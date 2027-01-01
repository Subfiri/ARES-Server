using System.Net;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>What a player owns while an operator has changed the sizes of the stash, and after they are as shipped again.</summary>
public sealed class ChangedStashSizeTests : IDisposable
{
    private const string Ammo = "DA_Item_LightAmmo";

    // An item that does not stack, so that each one needs its own slot.
    private const string Single = ItemTechnicalNames.SnapHook;

    // A container the stash's slot takes and the shipped content does not define.
    private const long AddedSize = -2018598597;

    private static readonly IReadOnlyDictionary<InventoryArea, string> s_places = new Dictionary<InventoryArea, string>
    {
        [InventoryArea.Augment] = CarriedPlaces.Augment,
        [InventoryArea.Shield] = CarriedPlaces.Shield,
        [InventoryArea.MainWeapon] = CarriedPlaces.MainWeapon,
        [InventoryArea.SecondaryWeapon] = CarriedPlaces.SecondaryWeapon,
        [InventoryArea.Backpack] = CarriedPlaces.Backpack,
        [InventoryArea.QuickUse] = CarriedPlaces.QuickUse,
        [InventoryArea.SafePockets] = CarriedPlaces.SafePockets,
        [InventoryArea.Auxiliary] = CarriedPlaces.Auxiliary,
    };

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    // The game unloads a backpack by the inventory it got, also while it shows the stash empty.
    [Theory]
    [InlineData(100, 40)]
    [InlineData(50, 40)]
    [InlineData(30, 40)]
    public void Two_raids_with_another_number_of_slots_lose_nothing(int slots, int items)
    {
        InventoryStore store = Open(TestCatalog.Real);
        Equip(store, TestCatalog.StashContainer, items);
        Dictionary<string, long> owned = Owned(store.Inventory);

        store = Open(Changed(stash => Size(stash, TestCatalog.StashContainer)["slotConfig"]!["numberOfSlots"] = slots));
        PlayTwice(store, owned);

        Assert.Equal(slots < items, store.Inventory.Loadout.Backpack.Items.Count > 0);
        Assert.Equal(owned, Owned(Open(TestCatalog.Real).Inventory));
    }

    [Fact]
    public void A_bought_size_that_is_taken_out_again_leaves_every_item()
    {
        InventoryStore store = Open(TestCatalog.Real);
        long largest = TestCatalog.Content.Stash.Tiers[^1].GameAssetId;
        Equip(store, largest, TestCatalog.Real.StashCapacity(new PlayerStash(largest, [])));
        Dictionary<string, long> owned = Owned(store.Inventory);

        InventoryCatalog added = Changed(AddSize);
        store = Open(added);
        Buy(store, largest);
        PlayTwice(store, owned);
        Assert.Empty(store.Inventory.Loadout.Backpack.Items);

        PlayerInventory shipped = Open(TestCatalog.Real).Inventory;
        Assert.Equal(largest, shipped.Stash.ContainerAssetId);
        Assert.True(shipped.Stash.Items.Count > TestCatalog.Real.StashCapacity(shipped.Stash));
        Assert.Equal(owned, Owned(shipped));
    }

    // Without a slot to put an item into, the game names none or one the inventory does not have.
    [Fact]
    public void A_move_without_a_place_in_the_stash_changes_nothing()
    {
        InventoryStore store = Open(TestCatalog.Real);
        Equip(store, TestCatalog.StashContainer, 40);
        store = Open(Changed(stash => Size(stash, TestCatalog.StashContainer)["slotConfig"]!["numberOfSlots"] = 30));
        string before = _database.InventoryJson;
        string carried = store.Inventory.Loadout.Backpack.Items[0].InstanceId;

        foreach (string[] parents in new string[][] { [], [""], ["unknown"] })
        {
            Assert.Equal(400, store.Commit(new InventoryOperationsRequest([new SetItemParents(carried, parents)], ""), DateTimeOffset.UnixEpoch).StatusCode);
        }

        Assert.Equal(before, _database.InventoryJson);
    }

    [Fact]
    public async Task The_game_starts_with_a_size_that_is_gone()
    {
        await using HostHarness host = new();
        await host.InitializeAsync();
        // The first request gives the account its stash.
        Assert.Equal(HttpStatusCode.OK, (await host.Post("/v1/shared/manifest", new { })).StatusCode);
        await host.RestartAsync(() => ReplaceSize(host.Database, AddedSize));

        HttpResponseMessage manifest = await host.Post("/v1/shared/manifest", new { });

        Assert.Equal(HttpStatusCode.OK, manifest.StatusCode);
    }

    private static void ReplaceSize(TestDatabase database, long size)
    {
        string saved = database.InventoryJson;
        string changed = saved.Replace($"\"containerAssetId\" : {TestCatalog.StashContainer}", $"\"containerAssetId\" : {size}", StringComparison.Ordinal);
        Assert.NotEqual(saved, changed);
        database.ReplaceInventory(changed);
    }

    private InventoryStore Open(InventoryCatalog catalog)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog);
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    // The shipped content with changes to its stash.
    private InventoryCatalog Changed(Action<JsonObject> change)
    {
        string directory = Path.Combine(_database.Directory, Guid.NewGuid().ToString("N"));
        ShippedContent.CopyTo(directory);
        string file = Path.Combine(directory, AresContent.StashFile);
        JsonObject stash = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        change(stash);
        File.WriteAllText(file, stash.ToJsonString());
        AresContent content = AresContent.Load(directory);
        return new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash));
    }

    private static JsonObject Size(JsonObject stash, long size) =>
        stash["definitions"]!.AsArray().Single(definition => (long)definition!["gameAssetId"]! == size)!.AsObject();

    // One more size after the largest.
    private static void AddSize(JsonObject stash)
    {
        JsonObject last = Size(stash, TestCatalog.Content.Stash.Tiers[^1].GameAssetId);
        JsonObject added = last.DeepClone().AsObject();
        added["gameAssetId"] = AddedSize;
        added["slotConfig"]!["numberOfSlots"] = 352;
        stash["definitions"]!.AsArray().Add(added);
        last["upgrade"] = Size(stash, TestCatalog.Content.Stash.Tiers[^2].GameAssetId)["upgrade"]!.DeepClone();
        last["upgrade"]!["nextItemGameAssetId"] = AddedSize;
    }

    // Fills the stash with part stacks of ammunition and items that do not stack and gives the player a loadout.
    private static void Equip(InventoryStore store, long size, int items)
    {
        long weapon = TestCatalog.Definitions.AssetIds.Values.Where(asset => !TestCatalog.Definitions.ByAsset[asset].Stackable)
            .MaxBy(asset => TestCatalog.Definitions.ModSlots(asset).Count);
        long slot = TestCatalog.Definitions.ModSlots(weapon)[0];
        OwnedItem gun = New("gun", TestCatalog.Real.TechnicalName(weapon), 1).WithMods(
            [New("mod", TestCatalog.Real.TechnicalName(((SingleItemSlot)TestCatalog.Definitions.ByAsset[slot].SlotConfig!).AllowedSlotAssetIds[0]), 1) with { Slot = 0 }]);
        store.Import(store.Inventory with
        {
            Stash = store.Inventory.Stash with
            {
                ContainerAssetId = size,
                Items = [.. Enumerable.Range(0, items).Select(index => index < 2 ? New($"ammo-{index}", Ammo, 5) : New($"single-{index}", Single, 1))],
            },
            Loadout = PlayerInventory.Empty.Loadout with
            {
                MainWeapon = gun,
                Backpack = new PlayerItemContainer([New("carried-ammo", Ammo, 7) with { Slot = 0 }, New("carried-single", Single, 1) with { Slot = 1 }]),
            },
        }, store.Inventory.Revision);
        store.AddItem(ItemTechnicalNames.Coins, DateTimeOffset.UnixEpoch, 5000000);
    }

    private static void Buy(InventoryStore store, long size)
    {
        string container = store.Snapshot.Items.Single(item => item.GameAssetId == size).InstanceId;
        Assert.Equal(200, store.Commit(new InventoryOperationsRequest([new UpgradeItem(container, null, AddedSize)], ""), DateTimeOffset.UnixEpoch).StatusCode);
        Assert.Equal(AddedSize, store.Inventory.Stash.ContainerAssetId);
    }

    // Two raids with the own loadout, each with loot, and after each the game unloads the backpack.
    private static void PlayTwice(InventoryStore store, Dictionary<string, long> owned)
    {
        foreach (int raid in new[] { 0, 1 })
        {
            string ticket = Guid.NewGuid().ToString("D");
            PlayerLoadout reserved = store.Reserve(ticket);
            HashSet<int?> used = [.. store.Inventory.Loadout.Backpack.Items.Select(item => item.Slot)];
            OwnedItem[] loot =
            [
                .. Enumerable.Range(0, 10).Where(slot => !used.Contains(slot)).Take(3)
                    .Select((slot, index) => (index == 0 ? New($"loot-{raid}-{slot}", Ammo, 9) : New($"loot-{raid}-{slot}", Single, 1)) with { Slot = slot }),
            ];
            foreach (OwnedItem item in loot)
            {
                owned[item.Type] = owned.GetValueOrDefault(item.Type) + item.Quantity;
            }

            CarriedItem[] home =
            [
                .. s_places.SelectMany(place => InventoryAreas.Items(store.Inventory, place.Key).Select(item => Carried(place.Value, item))),
                .. loot.Select(item => Carried(CarriedPlaces.Backpack, item)),
            ];
            Assert.Equal(RaidSettlement.Saved,
                store.Settle(new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, home), DateTimeOffset.UnixEpoch));
            Assert.Equal(owned, Owned(store.Inventory));

            InventoryOperation[] unloading = [.. Unloading(store)];
            if (unloading.Length > 0)
            {
                Assert.Equal(200, store.Commit(new InventoryOperationsRequest(unloading, $"unload-{raid}"), DateTimeOffset.UnixEpoch).StatusCode);
            }

            Assert.Equal(owned, Owned(store.Inventory));
            Assert.Equal("mod", Assert.Single(store.Inventory.Loadout.MainWeapon!.Mods!).InstanceId);
        }
    }

    // Fills stacks of the stash first, then free slots, as the game does; what has no room stays.
    private static IEnumerable<InventoryOperation> Unloading(InventoryStore store)
    {
        Dictionary<string, InventoryItem> items = store.Snapshot.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        InventoryItem[] slots = [.. items[items.Values.Single(item => item.GameAssetId == store.Inventory.Stash.ContainerAssetId).InstanceId].Slots.Select(id => items[id])];
        Queue<string> free = new(slots.Where(slot => slot.Slots.Count == 0).Select(slot => slot.InstanceId));
        Dictionary<string, long> amounts = slots.SelectMany(slot => slot.Slots).ToDictionary(id => id, id => items[id].Amount, StringComparer.Ordinal);
        foreach (OwnedItem item in store.Inventory.Loadout.Backpack.Items)
        {
            long left = item.Quantity;
            long most = TestCatalog.Definitions.ByAsset[TestCatalog.Asset(item.Type)].MaxAmount;
            foreach (string stack in most > 1 ? amounts.Keys.Where(id => items[id].GameAssetId == TestCatalog.Asset(item.Type)).ToArray() : [])
            {
                long moved = Math.Min(left, most - amounts[stack]);
                if (moved <= 0)
                {
                    continue;
                }

                yield return new MoveItemAmount(item.InstanceId, stack, moved);
                amounts[stack] += moved;
                left -= moved;
            }

            if (left > 0 && free.TryDequeue(out string? slot))
            {
                yield return new SetItemParents(item.InstanceId, [slot]);
            }
        }
    }

    private static CarriedItem Carried(string place, OwnedItem item) =>
        new(place, item.Slot ?? 0, Record(item)) { Mods = [.. (item.Mods ?? []).Select(mod => new CarriedMod(mod.Slot!.Value, Record(mod)))] };

    private static InventoryItem Record(OwnedItem item) =>
        new(item.InstanceId, TestCatalog.Asset(item.Type), item.Quantity, [], item.Durability, item.MaxDurability, "", "", 0);

    private static OwnedItem New(string id, string type, long quantity) => new(id, type, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, "test", 0);

    // How much the player owns of each item, wherever it is; coins are in the wallet and not counted.
    private static Dictionary<string, long> Owned(PlayerInventory inventory) => Enum.GetValues<InventoryArea>().Where(area => area != InventoryArea.Wallet)
        .SelectMany(area => InventoryAreas.Items(inventory, area)).SelectMany(item => (IEnumerable<OwnedItem>)[item, .. item.Mods ?? []])
        .GroupBy(item => item.Type).ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity), StringComparer.Ordinal);
}
