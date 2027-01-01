using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>Players whose save no longer fits the content or the game data: they load, and nothing they have is lost.</summary>
public sealed class ChangedContentTests : IDisposable
{
    private const string Ammo = "DA_Item_LightAmmo";
    private const string Gone = "DA_Item_Gone";
    private const long Unknown = 123456789;

    private static readonly long s_weapon = TestCatalog.Definitions.AssetIds.Values.Where(asset => !TestCatalog.Definitions.ByAsset[asset].Stackable)
        .MaxBy(asset => TestCatalog.Definitions.ModSlots(asset).Count);

    private readonly TestDatabase _database = new();
    private readonly StringWriter _log = new();

    private static string Weapon => TestCatalog.Real.TechnicalName(s_weapon);

    private static string Mod => TestCatalog.Real.TechnicalName(
        ((SingleItemSlot)TestCatalog.Definitions.ByAsset[TestCatalog.Definitions.ModSlots(s_weapon)[0]].SlotConfig!).AllowedSlotAssetIds[0]);

    private static long AmmoLimit => TestCatalog.Definitions.ByAsset[TestCatalog.Asset(Ammo)].MaxAmount;

    public void Dispose()
    {
        _database.Dispose();
        _log.Dispose();
    }

    // Every size but the upgrades: one nobody knows, the spare ones of the game and a Bonus size.
    [Theory]
    [InlineData(Unknown)]
    [InlineData(935293732)]
    [InlineData(-1773924766)]
    [InlineData(282172005)]
    [InlineData(-379442490)]
    public void A_stash_size_that_is_no_upgrade_becomes_the_largest(long container)
    {
        Change(saved =>
        {
            saved["stash"]!["containerAssetId"] = container;
            for (int i = 0; i < 300; i++)
            {
                Stash(saved).Add(Item($"item-{i}", ItemTechnicalNames.SnapHook, 1));
            }
        });

        PlayerStash stash = Open().Inventory.Stash;

        Assert.Equal(TestCatalog.Content.Stash.Tiers[^1].GameAssetId, stash.ContainerAssetId);
        Assert.Equal(301, stash.Items.Count);
        Assert.Contains($"\"player_data\":\"unknown_stash_container\",\"player\":{TestDatabase.UserId},\"containers\":[{container},", Log, StringComparison.Ordinal);
    }

    [Fact]
    public void What_is_not_known_is_set_aside_and_not_shown()
    {
        Change(saved =>
        {
            Stash(saved).Add(Item("stash", Gone, 7));
            Items(saved, "backpack").Add(Item("backpack", Gone, 1, 0));
            saved["loadout"]!["augment"] = Item("augment", Gone, 1);
            saved["loadout"]!["mainWeapon"] = Armed("gun", Item("mod", Gone, 1, 0));
            saved["unlocks"]!.AsArray().Add(Unknown);
            saved["workshop"]!["stations"]!.AsArray().Add(new JsonObject { ["assetId"] = Unknown, ["slot"] = 50 });
            saved["offerTransactions"] = new JsonArray(new JsonObject { ["offerId"] = Unknown, ["startTime"] = 0, ["amount"] = 1 });
        });

        InventoryStore store = Open();

        PlayerInventory inventory = store.Inventory;
        Assert.Equal(["stash", "augment", "mod", "backpack"], inventory.SetAside!.Items.Select(item => item.InstanceId));
        Assert.Equal(7, inventory.SetAside.Items[0].Quantity);
        Assert.Equal([Unknown], inventory.SetAside.Unlocks);
        Assert.Equal([new PlayerStation(Unknown, 50)], inventory.SetAside.Stations);
        Assert.Equal([new PlayerOfferTransaction(Unknown, 0, 1)], inventory.SetAside.OfferTransactions);
        Assert.Equal(("gun", null), (inventory.Loadout.MainWeapon!.InstanceId, inventory.Loadout.MainWeapon.Mods));
        Assert.DoesNotContain(store.Snapshot.Items, item => item.InstanceId is "stash" or "augment" or "mod" or "backpack");
        Assert.Contains($"\"player_data\":\"set_aside\",\"player\":{TestDatabase.UserId},\"items\":[\"{Gone}\"],\"unlocks\":[{Unknown}],\"stations\":[{Unknown}],\"offers\":[{Unknown}]",
            Log, StringComparison.Ordinal);
    }

    [Fact]
    public void What_was_set_aside_stays_so_through_raids_and_changes()
    {
        Change(saved => Stash(saved).Add(Item("gone", Gone, 7)));
        InventoryStore store = Open();
        string ticket = Guid.NewGuid().ToString("D");
        _ = store.Reserve(ticket);
        store.Release(ticket);
        store.AddItem(ItemTechnicalNames.RubberDuck, DateTimeOffset.UnixEpoch);

        store = Open();

        OwnedItem gone = Assert.Single(store.Inventory.SetAside!.Items);
        Assert.Equal(("gone", Gone, 7), (gone.InstanceId, gone.Type, gone.Quantity));
        Assert.Contains("\"setAside\"", _database.InventoryJson, StringComparison.Ordinal);
    }

    // Items past the slots are sent to the game, and a request is saved together with its reply: neither must touch what is set aside.
    [Fact]
    public void A_request_neither_shows_nor_loses_what_was_set_aside()
    {
        Change(saved =>
        {
            Stash(saved).Add(Item("gone", Gone, 7));
            for (int i = 0; i < TestCatalog.StashSlotCount; i++)
            {
                Stash(saved).Add(Item($"item-{i}", ItemTechnicalNames.SnapHook, 1));
            }
        });
        string before = _database.InventoryJson;
        InventoryStore store = Open();
        Assert.Contains(store.Snapshot.Items, item => item.InstanceId == $"item-{TestCatalog.StashSlotCount - 1}");
        Assert.DoesNotContain(store.Snapshot.Items, item => item.InstanceId == "gone");

        Assert.Equal(400, store.Once(new RequestKey("refused", new string('a', 64)), () =>
        {
            store.SetExperience(5);
            return ServiceReply.Error(400, "refused");
        }).StatusCode);
        Assert.Equal(before, _database.InventoryJson);
        Assert.Equal("gone", Assert.Single(store.Inventory.SetAside!.Items).InstanceId);

        Assert.Equal(200, store.Once(new RequestKey("nothing", new string('b', 64)), () => ServiceReply.Ok(new JsonObject())).StatusCode);
        Assert.Equal(before, _database.InventoryJson);

        Assert.Equal(200, store.Once(new RequestKey("carried-out", new string('c', 64)), () =>
        {
            store.SetExperience(5);
            return ServiceReply.Ok(new JsonObject());
        }).StatusCode);
        PlayerInventory after = Open().Inventory;
        Assert.Equal((5L, "gone"), (after.Experience, Assert.Single(after.SetAside!.Items).InstanceId));
        Assert.Equal("carried-out", Assert.Single(after.OperationReceipts).RequestId);
    }

    [Fact]
    public void What_is_known_again_comes_back()
    {
        long station = TestCatalog.Content.Workshop.Stations.Values.Except(TestCatalog.Content.Workshop.StartingStations.Select(TestCatalog.Content.Workshop.FirstLevel)).First();
        long offer = TestCatalog.Content.TraderOffers.First(offer => offer.Limited.MaxAmount > 0).OfferId;
        long unlock = TestCatalog.Real.RecipeUnlocks[0];
        Change(saved => saved["setAside"] = new JsonObject
        {
            ["items"] = new JsonArray(Item("ammo", Ammo, 5), Item("still", Gone, 1)),
            ["unlocks"] = new JsonArray(unlock, Unknown),
            ["stations"] = new JsonArray(new JsonObject { ["assetId"] = station, ["slot"] = 0 }),
            ["offerTransactions"] = new JsonArray(new JsonObject { ["offerId"] = offer, ["startTime"] = 0, ["amount"] = 1 }),
        });

        PlayerInventory inventory = Open().Inventory;

        Assert.Equal(5, Assert.Single(inventory.Stash.Items, item => item.InstanceId == "ammo").Quantity);
        Assert.Contains(unlock, inventory.Unlocks);
        Assert.Contains(inventory.Workshop!.Stations, owned => owned.AssetId == station);
        Assert.Contains(new PlayerOfferTransaction(offer, 0, 1), inventory.OfferTransactions);
        Assert.Equal("still", Assert.Single(inventory.SetAside!.Items).InstanceId);
        Assert.Equal([Unknown], inventory.SetAside.Unlocks);
        Assert.Empty(inventory.SetAside.Stations);
        Assert.Empty(inventory.SetAside.OfferTransactions);
        Assert.Contains($"\"player_data\":\"set_aside_returned\",\"player\":{TestDatabase.UserId},\"count\":4", Log, StringComparison.Ordinal);

        string saved = _database.InventoryJson;
        _ = Open();
        Assert.Equal(saved, _database.InventoryJson);
    }

    // Two bought offers are gone and one has no limit any more, and the stash holds more than it has slots.
    [Fact]
    public void Purchases_of_lost_offers_stay_through_a_raid_and_count_again_once_the_offers_are_back()
    {
        const int Count = 400;
        long[] gone = [Unknown, Unknown + 1];
        long unlimited = TestCatalog.Content.TraderOffers.First(offer => offer.Limited.MaxAmount == 0).OfferId;
        PlayerOfferTransaction[] bought = [.. gone.Append(unlimited).Select(offer => new PlayerOfferTransaction(offer, 0, 1))];
        Change(saved =>
        {
            saved["offerTransactions"] = new JsonArray([.. bought.Select(JsonNode (purchase) =>
                new JsonObject { ["offerId"] = purchase.OfferId, ["startTime"] = purchase.StartTime, ["amount"] = purchase.Amount })]);
            for (int i = Stash(saved).Count; i < Count; i++)
            {
                Stash(saved).Add(Item($"item-{i}", ItemTechnicalNames.SnapHook, 1));
            }
        });

        InventoryStore store = Open();
        Assert.Equal(bought, store.Inventory.SetAside!.OfferTransactions);
        Assert.Empty(store.Inventory.OfferTransactions);
        Assert.Empty(store.TimedOfferTransactions(DateTimeOffset.UnixEpoch).TimedOfferTransactions);
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout reserved = store.Reserve(ticket);

        store = Open();
        CarriedItem loot = new(CarriedPlaces.Backpack, 0,
            new InventoryItem("loot", TestCatalog.Asset(Ammo), 5, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "", 0));
        Assert.Equal(RaidSettlement.Saved,
            store.Settle(new RaidResult(ticket, TestDatabase.UserId, reserved.Revision, RaidOutcomes.Extracted, [loot]), DateTimeOffset.UnixEpoch));

        store = Open();
        Assert.Equal(bought, store.Inventory.SetAside!.OfferTransactions);
        Assert.Equal(Count, store.Inventory.Stash.Items.Count);
        Assert.Equal("loot", Assert.Single(store.Inventory.Loadout.Backpack.Items).InstanceId);

        store = Open(WithOffers(gone, unlimited));
        Assert.Equal(bought, store.Inventory.OfferTransactions);
        Assert.Null(store.Inventory.SetAside);
    }

    [Fact]
    public void An_item_whose_id_the_player_has_by_now_does_not_come_back()
    {
        Change(saved =>
        {
            Stash(saved).Add(Item("same", ItemTechnicalNames.SnapHook, 1));
            saved["setAside"] = new JsonObject { ["items"] = new JsonArray(Item("same", Ammo, 5)) };
        });

        PlayerInventory inventory = Open().Inventory;

        Assert.Equal(ItemTechnicalNames.SnapHook, Assert.Single(inventory.Stash.Items, item => item.InstanceId == "same").Type);
        Assert.Equal(Ammo, Assert.Single(inventory.SetAside!.Items).Type);
    }

    [Fact]
    public void A_station_comes_back_with_the_higher_of_its_levels()
    {
        ItemDescription low = TestCatalog.Content.Workshop.Definitions.First(level => TestCatalog.Content.Workshop.IsStation(level.GameAssetId)
            && level.Upgrade is { NextItemGameAssetId: not 0 } && TestCatalog.Content.Workshop.FirstLevel(level.GameAssetId) == level.GameAssetId);
        long high = low.Upgrade!.NextItemGameAssetId;
        Change(saved =>
        {
            saved["workshop"]!["stations"] = new JsonArray(new JsonObject { ["assetId"] = low.GameAssetId, ["slot"] = 0 });
            saved["setAside"] = new JsonObject { ["stations"] = new JsonArray(new JsonObject { ["assetId"] = high, ["slot"] = 0 }) };
        });

        PlayerInventory inventory = Open().Inventory;

        Assert.Equal(high, Assert.Single(inventory.Workshop!.Stations).AssetId);
        Assert.Equal(low.GameAssetId, Assert.Single(inventory.SetAside!.Stations).AssetId);
        Assert.Contains("\"set_aside_returned\"", Log, StringComparison.Ordinal);
        Assert.Contains("\"count\":1", Log, StringComparison.Ordinal);
    }

    [Fact]
    public void A_weapon_comes_back_without_the_mods_that_are_still_unknown()
    {
        Change(saved => saved["setAside"] = new JsonObject { ["items"] = new JsonArray(Armed("gun", Item("mod", Gone, 1, 0))) });

        PlayerInventory inventory = Open().Inventory;

        Assert.Null(Assert.Single(inventory.Stash.Items, item => item.InstanceId == "gun").Mods);
        Assert.Equal("mod", Assert.Single(inventory.SetAside!.Items).InstanceId);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void A_weapon_comes_back_only_with_room_for_the_mods_it_no_longer_takes(int room, bool back)
    {
        Change(saved =>
        {
            for (int i = Stash(saved).Count; i < TestCatalog.StashSlotCount - room; i++)
            {
                Stash(saved).Add(Item($"item-{i}", ItemTechnicalNames.SnapHook, 1));
            }

            saved["setAside"] = new JsonObject { ["items"] = new JsonArray(Armed("gun", Item("mod", Ammo, 1, 0))) };
        });

        PlayerInventory inventory = Open().Inventory;

        Assert.Equal(back, inventory.SetAside is null);
        Assert.Equal(back ? 2 : 0, inventory.Stash.Items.Count(item => item.InstanceId is "gun" or "mod"));
    }

    [Fact]
    public void A_stack_over_the_limit_becomes_several()
    {
        Change(saved => Items(saved, "backpack").Add(Item("ammo", Ammo, 2 * AmmoLimit + 1, 0)));

        PlayerInventory inventory = Open().Inventory;

        Assert.Equal(("ammo", AmmoLimit), (inventory.Loadout.Backpack.Items[0].InstanceId, inventory.Loadout.Backpack.Items[0].Quantity));
        Assert.Equal([AmmoLimit, 1], inventory.Stash.Items.Where(item => item.Type == Ammo).Select(item => item.Quantity));
        Assert.Null(inventory.SetAside);
        Assert.Contains($"\"player_data\":\"stack_over_limit\",\"player\":{TestDatabase.UserId},\"items\":[\"{Ammo}\"]", Log, StringComparison.Ordinal);
    }

    [Fact]
    public void What_of_a_stack_has_no_room_waits_until_there_is_some()
    {
        int free = TestCatalog.StashSlotCount - 1;
        long all = (free + 5) * AmmoLimit;
        Change(saved => Stash(saved).Add(Item("ammo", Ammo, all)));

        InventoryStore store = Open();
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        Assert.Equal(TestCatalog.StashSlotCount, store.Inventory.Stash.Items.Count);
        Assert.Equal(all, Total(store.Inventory));

        PlayerInventory inventory = store.Inventory;
        store.Import(inventory with { Stash = inventory.Stash with { Items = [.. inventory.Stash.Items.Where(item => item.Type == Ammo).Take(10)] } }, inventory.Revision);
        inventory = Open().Inventory;

        Assert.Null(inventory.SetAside);
        Assert.Equal(15 * AmmoLimit, Total(inventory));
        Assert.Equal(15, inventory.Stash.Items.Count);
        return;

        static long Total(PlayerInventory inventory) => inventory.Stash.Items.Concat(inventory.SetAside?.Items ?? []).Where(item => item.Type == Ammo).Sum(item => item.Quantity);
    }

    [Fact]
    public void Coins_over_the_limit_are_set_aside()
    {
        long limit = TestCatalog.Definitions.ByAsset[TestCatalog.Asset(ItemTechnicalNames.Coins)].MaxAmount;
        Change(saved => saved["wallet"] = new JsonArray(Item("coins", ItemTechnicalNames.Coins, limit + 5)));

        PlayerInventory inventory = Open().Inventory;

        Assert.Equal(limit, Assert.Single(inventory.Wallet, item => item.Type == ItemTechnicalNames.Coins).Quantity);
        Assert.Equal(5, Assert.Single(inventory.SetAside!.Items).Quantity);
    }

    [Theory]
    [InlineData("mainWeapon", Ammo)]
    [InlineData("shield", Ammo)]
    [InlineData("augment", null)]
    public void Equipment_its_place_no_longer_takes_goes_to_the_stash(string place, string? type)
    {
        Change(saved => saved["loadout"]![place] = Item("item", type ?? Weapon, 1));

        PlayerInventory inventory = Open().Inventory;

        Assert.Equal((null, null, null), (inventory.Loadout.MainWeapon, inventory.Loadout.Shield, inventory.Loadout.Augment));
        Assert.Contains(inventory.Stash.Items, item => item.InstanceId == "item");
        Assert.Contains($"\"player_data\":\"carried_without_slot\",\"player\":{TestDatabase.UserId},\"count\":1", Log, StringComparison.Ordinal);
    }

    [Fact]
    public void Carried_items_and_mods_their_slots_no_longer_take_go_to_the_stash()
    {
        Change(saved =>
        {
            JsonObject gun = Armed("gun", Item("mod", Mod, 1, 0));
            gun["slot"] = 0;
            Items(saved, "quickUse").Add(gun);
            saved["loadout"]!["mainWeapon"] = Armed("main", Item("past", Mod, 1, 20), Item("wrong", Ammo, 1, 0));
        });

        PlayerInventory inventory = Open().Inventory;

        Assert.Equal("mod", Assert.Single(Assert.Single(inventory.Stash.Items, item => item.InstanceId == "gun").Mods!).InstanceId);
        Assert.Null(inventory.Loadout.MainWeapon!.Mods);
        Assert.All(["past", "wrong"], id => Assert.Null(Assert.Single(inventory.Stash.Items, item => item.InstanceId == id).Slot));
    }

    public static TheoryData<string, string> Refused => new()
    {
        { "two items in one slot", $"An item of Backpack is in the slot of another item: {Ammo} (slot=0" },
        { "no slot", $"An item of Backpack has no slot: {Ammo}" },
        { "one id twice", $"An item of Backpack has the id of another item: {Ammo}" },
        { "none", $"An item of Stash is malformed: {Ammo}" },
        { "coins in the stash", $"Currencies belong in the wallet, one stack each: {ItemTechnicalNames.Coins} in Stash" },
        { "an unlock twice", "Invalid unlock items" },
        { "none of an unknown item", $"An item that is set aside is malformed: {Gone}" },
        { "a member of a newer version", "The saved PlayerInventory has a member that is missing, unknown or of another kind at $.newer" },
        { "a number that is a text", "The saved PlayerInventory has a member that is missing, unknown or of another kind at $.stash.containerAssetId" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void What_no_change_of_the_content_explains_is_refused_with_its_place(string damage, string problem)
    {
        Change(saved =>
        {
            switch (damage)
            {
                case "two items in one slot":
                    Items(saved, "backpack").Add(Item("a", Ammo, 5, 0));
                    Items(saved, "backpack").Add(Item("b", Ammo, 5, 0));
                    break;
                case "no slot":
                    Items(saved, "backpack").Add(Item("a", Ammo, 5));
                    break;
                case "one id twice":
                    Stash(saved).Add(Item("a", Ammo, 5));
                    Items(saved, "backpack").Add(Item("a", Ammo, 5, 0));
                    break;
                case "none":
                    Stash(saved).Add(Item("a", Ammo, 0));
                    break;
                case "none of an unknown item":
                    Stash(saved).Add(Item("a", Gone, 0));
                    break;
                case "coins in the stash":
                    Stash(saved).Add(Item("a", ItemTechnicalNames.Coins, 5));
                    break;
                case "an unlock twice":
                    saved["unlocks"]!.AsArray().Add(saved["unlocks"]![0]!.DeepClone());
                    break;
                case "a member of a newer version":
                    saved["newer"] = 1;
                    break;
                default:
                    saved["stash"]!["containerAssetId"] = "text";
                    break;
            }
        });
        string before = _database.InventoryJson;

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => Open());

        Assert.StartsWith(problem, error.Message, StringComparison.Ordinal);
        Assert.Equal(before, _database.InventoryJson);
    }

    private string Log => _log.ToString();

    private void Change(Action<JsonObject> change)
    {
        _ = Open();
        _log.GetStringBuilder().Clear();
        JsonObject saved = JsonNode.Parse(_database.InventoryJson)!.AsObject();
        change(saved);
        _database.ReplaceInventory(saved.ToJsonString());
    }

    // The shipped content with a limit on an offer that has none, and copies of it under other ids.
    private InventoryCatalog WithOffers(IEnumerable<long> added, long unlimited)
    {
        string directory = Path.Combine(_database.Directory, "content");
        ShippedContent.CopyTo(directory);
        string file = Path.Combine(directory, AresContent.TraderOffersFile);
        JsonArray offers = JsonNode.Parse(File.ReadAllText(file))!.AsArray();
        JsonObject offer = offers.Single(offer => (long)offer!["offerId"]! == unlimited)!.AsObject();
        offer["limited"] = new JsonObject { ["refreshInterval"] = 86400, ["maxAmount"] = 3 };
        foreach (long id in added)
        {
            JsonObject copy = offer.DeepClone().AsObject();
            copy["offerId"] = id;
            offers.Add(copy);
        }

        File.WriteAllText(file, offers.ToJsonString());
        AresContent content = AresContent.Load(directory);
        return new InventoryCatalog(TestCatalog.Data, content, StashUpgradePrices.Of(content.Stash));
    }

    private InventoryStore Open(InventoryCatalog? catalog = null)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, catalog ?? TestCatalog.Real, new JsonEventLog(_log));
        store.InitializeLayout(DateTimeOffset.UnixEpoch);
        return store;
    }

    private static JsonArray Stash(JsonObject saved) => saved["stash"]!["items"]!.AsArray();

    private static JsonArray Items(JsonObject saved, string container) => saved["loadout"]![container]!["items"]!.AsArray();

    private static JsonObject Item(string id, string type, long quantity, int? slot = null)
    {
        JsonObject item = new() { ["instanceId"] = id, ["type"] = type, ["quantity"] = quantity, ["durability"] = 1.0, ["maxDurability"] = 1.0, ["etag"] = "test", ["updatedAt"] = 0 };
        if (slot is { } index)
        {
            item["slot"] = index;
        }

        return item;
    }

    private static JsonObject Armed(string id, params JsonNode[] mods)
    {
        JsonObject weapon = Item(id, Weapon, 1);
        weapon["mods"] = new JsonArray(mods);
        return weapon;
    }
}
