using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Players;
using Ares.Structs.Backend.Progression;
using static Ares.Host.Tests.WorkshopScenarios;

namespace Ares.Host.Tests;

/// <summary>Real-data tier: stencils are learned, and the skins they teach go on weapons and stay on them.</summary>
public sealed class WeaponSkinTests : IDisposable
{
    private const string Gun = "gun";
    private const string Blue = "CommonBlue";
    private const string Green = "CommonGreen";
    // A skin the Ferro cannot wear.
    private const string Unfitting = "Yeti";
    private const long UnknownSkin = 123_456_789;

    private readonly TestDatabase _database = new();

    private static ItemSkinCatalog Skins => TestCatalog.Data.ItemSkins;

    private static long GunAsset => TestCatalog.Asset(ItemTechnicalNames.FerroI);

    // What putting any skin on a weapon is paid with.
    private static long Parts => Assert.Single(TestCatalog.Content.SkinOffers.Where(offer => TestCatalog.Real.SkinOf(offer) is not null)
        .SelectMany(Cost).Select(price => price.GameAssetId).Distinct());

    [RealDataFact]
    public void Every_skin_has_an_offer_that_learns_its_stencil_and_one_that_puts_it_on()
    {
        Assert.Equal(21, Skins.All.Length);
        Assert.Equal(Skins.All, TestCatalog.Real.LearnableSkins);
        Assert.Equal(2 * Skins.All.Length, TestCatalog.Content.SkinOffers.Count);
        Assert.All(Skins.All, skin =>
        {
            OfferDescription learn = LearnOffer(skin);
            Assert.Equal([new ItemAssetAmount(skin.RecipeAssetId!.Value, 1)], Cost(learn));
            OfferDescription wear = WearOffer(skin);
            Assert.Equal([skin.UnlockAssetId!.Value], wear.RequiredItems.Select(required => required.ItemGameAssetId));
            Assert.Equal(skin.AssetId, TestCatalog.Real.SkinOf(wear));
        });
    }

    [RealDataFact]
    public void Learning_a_stencil_uses_it_up_and_can_be_done_once()
    {
        InventoryStore store = Create(Inventory(null));
        ItemSkin skin = Skins.ByIdentity[Blue];
        Assert.Equal("offer_requirements_not_met", Error(Learn(store, skin)));
        store.AddStencils([skin, skin], DateTimeOffset.UnixEpoch);

        Assert.Equal(200, Learn(store, skin).StatusCode);

        Assert.Contains(skin.UnlockAssetId!.Value, store.Inventory.Unlocks);
        Assert.Single(store.Snapshot.Items, item => item.GameAssetId == skin.UnlockAssetId);
        string saved = _database.InventoryJson;
        Assert.Equal(400, Learn(store, skin).StatusCode);
        Assert.Equal(saved, _database.InventoryJson);
        Assert.Single(store.Inventory.Stash.Items, item => item.Type == TestCatalog.Real.TechnicalName(skin.RecipeAssetId!.Value));
    }

    [RealDataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_learned_skin_is_put_on_a_weapon_for_its_parts_and_replaced_by_another(bool stash)
    {
        InventoryStore store = Create(stash ? Inventory(null, Weapon(), PartsStack()) : Inventory(Weapon(), PartsStack()));
        store.LearnSkins([Skins.ByIdentity[Blue], Skins.ByIdentity[Green]]);
        InventoryItem slot = SkinSlot(store);
        Assert.Empty(slot.Slots);

        AcceptBuildOfferResponse put = Assert.IsType<AcceptBuildOfferResponse>(PutOn(store, Skins.ByIdentity[Blue], slot.InstanceId).Body);

        InventoryItem blue = Assert.Single(put.Changeset.Items.Created);
        Assert.Equal((put.BuiltItem, Skins.ByIdentity[Blue].AssetId), (blue.InstanceId, blue.GameAssetId));
        Assert.Equal([blue.InstanceId], Assert.Single(put.Changeset.Items.Updated, item => item.InstanceId == slot.InstanceId).Slots);
        long left = 500 - Assert.Single(Cost(WearOffer(Skins.ByIdentity[Blue]))).Amount;
        Assert.Equal(left, PartsLeft(store));

        string saved = _database.InventoryJson;
        Assert.Equal("already_owned", Error(PutOn(store, Skins.ByIdentity[Blue], slot.InstanceId)));
        Assert.Equal(saved, _database.InventoryJson);

        AcceptBuildOfferResponse replaced = Assert.IsType<AcceptBuildOfferResponse>(PutOn(store, Skins.ByIdentity[Green], slot.InstanceId).Body);
        Assert.Contains(blue.InstanceId, replaced.Changeset.Items.Deleted);
        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        Assert.Equal((replaced.BuiltItem, Skins.ByIdentity[Green].AssetId), (WornBy(restarted)!.InstanceId, WornBy(restarted)!.GameAssetId));
        Assert.Equal(left - Assert.Single(Cost(WearOffer(Skins.ByIdentity[Green]))).Amount, PartsLeft(restarted));
    }

    [RealDataTheory]
    [InlineData("not learned", "offer_requirements_not_met")]
    [InlineData("stencil only", "offer_requirements_not_met")]
    [InlineData("no parts", "offer_cost_not_met")]
    [InlineData("does not fit", "invalid_skin_slot")]
    [InlineData("mod slot", "invalid_skin_slot")]
    [InlineData("the weapon itself", "invalid_skin_slot")]
    [InlineData("no slot", "invalid_skin_slot")]
    public void A_skin_that_cannot_be_put_on_is_refused_without_charge(string problem, string error)
    {
        InventoryStore store = Create(problem == "no parts" ? Inventory(Weapon()) : Inventory(Weapon(), PartsStack()));
        ItemSkin skin = Skins.ByIdentity[problem == "does not fit" ? Unfitting : Blue];
        if (problem == "stencil only")
        {
            store.AddStencils([skin], DateTimeOffset.UnixEpoch);
        }
        else if (problem != "not learned")
        {
            store.LearnSkins([skin]);
        }

        string saved = _database.InventoryJson;
        string? slot = problem switch
        {
            "mod slot" => store.Snapshot.Items.Single(item => item.InstanceId == Gun).Slots[0],
            "the weapon itself" => Gun,
            "no slot" => null,
            _ => SkinSlot(store).InstanceId,
        };

        Assert.Equal(error, Error(PutOn(store, skin, slot)));

        Assert.Equal(saved, _database.InventoryJson);
        Assert.Null(WornBy(store));
    }

    [RealDataFact]
    public void A_skin_is_not_moved_into_or_out_of_a_weapon()
    {
        InventoryStore store = Create(Inventory(Weapon(Blue)));
        InventoryItem slot = SkinSlot(store);
        string skin = Assert.Single(slot.Slots);
        string stash = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0];
        string saved = _database.InventoryJson;

        Assert.Equal(400, Commit(store, new SetItemParents(skin, [stash])).StatusCode);
        Assert.Equal(400, Commit(store, new SetItemParents(skin, [slot.InstanceId])).StatusCode);

        Assert.Equal(saved, _database.InventoryJson);
    }

    [RealDataFact]
    public void Every_weapon_lists_its_skin_slot_last_and_wears_every_skin_the_slot_allows()
    {
        foreach (long weapon in TestCatalog.Definitions.All.Select(item => item.GameAssetId).Where(asset => TestCatalog.Definitions.SkinSlot(asset) is not null))
        {
            ItemSkinSlot slot = Skins.SlotOf(weapon)!;
            PlayerInventory inventory = Inventory(null, Item(Gun, TestCatalog.Real.TechnicalName(weapon)));
            InventoryItem[] slots = SlotsOf(Snapshot(inventory));
            Assert.Equal(TestCatalog.Definitions.ModSlots(weapon).Append(slot.AssetId), slots.Select(item => item.GameAssetId));
            Assert.All(slot.Skins, skin =>
            {
                PlayerInventory worn = Inventory(null, Item(Gun, TestCatalog.Real.TechnicalName(weapon)) with { Skin = Worn(skin) });
                Assert.Equal(skin, WornIn(Snapshot(worn))!.GameAssetId);
                Assert.NotEqual(ItemSkinCatalog.NoSkinIndex, Skins.IndexOf(weapon, skin));
            });
        }
    }

    [RealDataFact]
    public void An_upgraded_repaired_or_moved_weapon_keeps_its_skin_and_a_sold_one_takes_it_along()
    {
        PlayerInventory start = Create(Inventory(Weapon(Blue))).Inventory;
        OwnedSkin skin = start.Loadout.MainWeapon!.Skin!;
        ItemUpgradeOption next = TestCatalog.Content.ItemUpgrades[GunAsset].Upgrades[0];
        PlayerWorkshop workshop = new([.. (next.Requirements ?? []).Select((required, slot) => new PlayerStation(required.GameAssetId, slot))]);
        PlayerInventory rich = Holding(start, next.Cost, workshop, []);

        PlayerInventory upgraded = Apply(rich, new UpgradeItem(Gun, null, next.NextItemGameAssetId), "upgrade");
        Assert.Equal((TestCatalog.Real.TechnicalName(next.NextItemGameAssetId), skin), (upgraded.Loadout.MainWeapon!.Type, upgraded.Loadout.MainWeapon.Skin));

        PlayerInventory worn = Holding(start, TestCatalog.Content.ItemRepairs[GunAsset].Cost, workshop, []);
        worn = worn with { Loadout = worn.Loadout with { MainWeapon = worn.Loadout.MainWeapon! with { Durability = 0.1 } } };
        PlayerInventory repaired = Apply(worn, new RepairItem(Gun, 1, new UpgradePayment([])), "repair");
        Assert.True(repaired.Loadout.MainWeapon!.Durability > 0.1);
        Assert.Equal(skin, repaired.Loadout.MainWeapon.Skin);

        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        string stash = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0];
        Assert.Equal(200, Commit(store, new SetItemParents(Gun, [stash])).StatusCode);
        Assert.Equal(skin, Assert.Single(store.Inventory.Stash.Items).Skin);

        Assert.Equal(200, Commit(store, new ScrapItem(Gun, null)).StatusCode);
        Assert.DoesNotContain(store.Snapshot.Items, item => item.InstanceId == skin.InstanceId);
    }

    [RealDataFact]
    public void A_skin_goes_into_the_raid_and_comes_home_as_it_was()
    {
        InventoryStore store = Create(Inventory(Weapon(Blue)));
        OwnedItem weapon = store.Inventory.Loadout.MainWeapon!;
        string ticket = Guid.NewGuid().ToString("D");
        PlayerLoadout loadout = store.Reserve(ticket);
        Assert.Equal(weapon.Skin!.InstanceId, LoadoutTree.Parse(TestCatalog.Definitions, loadout).Skins[Gun].InstanceId);

        Assert.Equal(RaidSettlement.Saved, store.Settle(Result(store, ticket, Record(weapon.InstanceId, weapon.Skin)), DateTimeOffset.UnixEpoch.AddDays(1)));

        Assert.Equal(weapon, store.Inventory.Loadout.MainWeapon);
    }

    [RealDataTheory]
    [InlineData(Blue, true)]
    [InlineData(Unfitting, false)]
    [InlineData(null, false)]
    public void A_weapon_found_in_a_raid_comes_home_with_its_skin_unless_it_cannot_wear_it(string? identity, bool worn)
    {
        InventoryStore store = Create(Inventory(null));
        string ticket = Guid.NewGuid().ToString("D");
        store.Reserve(ticket);
        OwnedSkin found = Worn(identity is null ? UnknownSkin : Skins.ByIdentity[identity].AssetId);

        Assert.Equal(RaidSettlement.Saved, store.Settle(Result(store, ticket, Record(Guid.NewGuid().ToString("D"), found)), DateTimeOffset.UnixEpoch));

        OwnedSkin? home = store.Inventory.Loadout.MainWeapon!.Skin;
        Assert.Equal(worn ? (found.InstanceId, found.AssetId) : (null, null), (home?.InstanceId, home?.AssetId));
        // Wearing a skin teaches nothing.
        Assert.DoesNotContain(store.Inventory.Unlocks, unlock => Skins.All.Any(skin => skin.UnlockAssetId == unlock));
    }

    [RealDataFact]
    public void An_inventory_saved_before_skins_loads_unchanged_and_an_unknown_skin_is_kept_but_not_shown()
    {
        InventoryStore store = Create(Inventory(Weapon()));
        Assert.DoesNotContain("\"skin\"", _database.InventoryJson, StringComparison.OrdinalIgnoreCase);
        PlayerInventory old = JsonSerializer.Deserialize<PlayerInventory>(_database.InventoryJson, InventoryStore.SerializationOptions)!;
        Assert.Null(old.Loadout.MainWeapon!.Skin);

        store.Import(Inventory(Weapon() with { Skin = Worn(UnknownSkin) }), store.Inventory.Revision);

        InventoryStore restarted = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        Assert.Equal(UnknownSkin, restarted.Inventory.Loadout.MainWeapon!.Skin!.AssetId);
        Assert.Null(WornBy(restarted));
        Assert.DoesNotContain(restarted.Snapshot.Items, item => item.GameAssetId == UnknownSkin);
        string ticket = Guid.NewGuid().ToString("D");
        Assert.Empty(LoadoutTree.Parse(TestCatalog.Definitions, restarted.Reserve(ticket)).Skins);

        // The raid never knew of it, so the weapon comes home without one: it is still there when the game data has it again.
        Assert.Equal(RaidSettlement.Saved, restarted.Settle(Result(restarted, ticket, Record(Gun, null)), DateTimeOffset.UnixEpoch));
        Assert.Equal(UnknownSkin, restarted.Inventory.Loadout.MainWeapon!.Skin!.AssetId);
    }

    [Fact]
    public void Game_data_without_skins_still_starts_and_offers_none()
    {
        InventoryCatalog catalog = SyntheticHost.Catalog(Path.Combine(_database.Directory, "content"));

        Assert.Empty(catalog.LearnableSkins);
        Assert.Null(catalog.OfferOnSale(SyntheticHost.SkinOfferId, 0));
        Assert.NotNull(catalog.OfferOnSale(SyntheticHost.StationOfferId, 0));
    }

    [RealDataFact]
    public void The_largest_stash_full_of_modded_weapons_with_skins_fits_next_to_every_cosmetic()
    {
        long tier = TestCatalog.StashContainer;
        while (TestCatalog.Content.Stash.Definitions.Single(definition => definition.GameAssetId == tier).Upgrade is not null)
        {
            tier = TestStash.Next(tier);
        }

        long gun = TestCatalog.Definitions.CarriedItems.Select(item => item.AssetId).Where(asset => Skins.SlotOf(asset) is { Skins.Count: > 0 })
            .MaxBy(asset => TestCatalog.Definitions.ModSlots(asset).Count);
        PlayerStash stash = new(tier, []);
        OwnedItem[] guns =
        [
            .. Enumerable.Range(0, TestCatalog.Real.StashCapacity(stash)).Select(index => (Item($"gun-{index}", TestCatalog.Real.TechnicalName(gun)) with
            {
                Skin = Worn(Skins.SlotOf(gun)!.Skins[0]),
            }).WithMods(TestCatalog.Definitions.ModSlots(gun).Select((slot, position) => Item($"mod-{index}-{position}",
                TestCatalog.Real.TechnicalName(((SingleItemSlot)TestCatalog.Definitions.ByAsset[slot].SlotConfig!).AllowedSlotAssetIds[0])) with { Slot = position }))),
        ];

        InventoryStore store = Create(Inventory(null) with { Stash = stash with { Items = guns } });
        store.GrantCosmetics(CosmeticSet.All);

        Assert.Equal(guns.Length, store.Snapshot.Items.Count(item => item.GameAssetId == Skins.SlotOf(gun)!.Skins[0]));
        Assert.InRange(store.Snapshot.Items.Count, 1, InventorySnapshots.MaximumSnapshotItems);
    }

    [RealDataFact]
    public void The_console_gives_one_or_all_stencils_and_skins()
    {
        InventoryStore store = Create(Inventory(null));
        using StringWriter output = new();
        using HostConsole console = new("plain", output);
        AccountDirectory accounts = new(_database.Store, TimeProvider.System);
        using PlayerRegistry players = new(_database.Store, accounts, TestCatalog.Real, new RaidScenarios([]), null, new JsonEventLog(TextWriter.Null), TimeProvider.System);
        console.Attach(new HostServices(accounts, players, null));

        Run("inventory tester skins commonblue");
        Assert.Equal([Skins.ByIdentity[Blue].UnlockAssetId!.Value], LearnedIn(store));
        Run("inventory tester skins ALL");
        Assert.Equal(Skins.All.Select(skin => skin.UnlockAssetId!.Value).Order(), LearnedIn(store).Order());
        Assert.Contains("Learned 20 weapon skins (1 already known).", output.ToString(), StringComparison.Ordinal);

        Run("inventory tester stencils Yeti");
        Assert.Equal(TestCatalog.Real.TechnicalName(Skins.ByIdentity[Unfitting].RecipeAssetId!.Value), Assert.Single(store.Inventory.Stash.Items).Type);
        Run("inventory tester stencils all");
        Assert.Equal(1 + Skins.All.Length, store.Inventory.Stash.Items.Count);

        string saved = _database.InventoryJson;
        Run("inventory tester skins");
        Run("inventory tester skins nothing");
        Run("inventory tester stencils Yeti extra");
        Assert.Equal(3, output.ToString().Split("Use inventory <account> s").Length - 1);
        Assert.Equal(saved, _database.InventoryJson);
        store.Reserve(Guid.NewGuid().ToString("D"));
        saved = _database.InventoryJson;
        Run("inventory tester stencils Yeti");
        Run("inventory tester skins all");
        Assert.Equal(saved, _database.InventoryJson);
        Assert.Contains("Weapon skins rejected: The inventory is reserved for a raid", output.ToString(), StringComparison.Ordinal);
        return;

        void Run(string command) => console.ExecuteCommand(command, () => { });
    }

    public void Dispose() => _database.Dispose();

    private static long[] LearnedIn(InventoryStore store) => [.. store.Inventory.Unlocks.Where(unlock => Skins.All.Any(skin => skin.UnlockAssetId == unlock))];

    private static OfferDescription LearnOffer(ItemSkin skin) =>
        TestCatalog.Content.SkinOffers.Single(offer => offer.RewardPackage.RewardedItems.Single().GameAssetId == skin.UnlockAssetId);

    private static OfferDescription WearOffer(ItemSkin skin) =>
        TestCatalog.Content.SkinOffers.Single(offer => offer.RewardPackage.RewardedItems.Single().GameAssetId == skin.AssetId);

    private static ServiceReply Learn(InventoryStore store, ItemSkin skin) =>
        store.Commit(store.OfferOperations(new AcceptOfferRequest(LearnOffer(skin).OfferId, [], 1)), DateTimeOffset.UnixEpoch);

    private static ServiceReply PutOn(InventoryStore store, ItemSkin skin, string? slot)
    {
        long offer = WearOffer(skin).OfferId;
        return store.BuildReply(store.Commit(store.BuildOperations(new AcceptBuildOfferRequest(offer, [], slot)), DateTimeOffset.UnixEpoch), offer);
    }

    private static ServiceReply Commit(InventoryStore store, InventoryOperation operation) =>
        store.Commit(new InventoryOperationsRequest([operation], ""), DateTimeOffset.UnixEpoch);

    private static InventorySnapshot Snapshot(PlayerInventory inventory) => InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, inventory).Snapshot;

    // The slots of the gun, in order.
    private static InventoryItem[] SlotsOf(InventorySnapshot snapshot) =>
        [.. snapshot.Items.Single(item => item.InstanceId == Gun).Slots.Select(slot => snapshot.Items.Single(item => item.InstanceId == slot))];

    private static InventoryItem SkinSlot(InventoryStore store) => SlotsOf(store.Snapshot)[^1];

    // The skin the menu shows on the gun.
    private static InventoryItem? WornIn(InventorySnapshot snapshot) =>
        SlotsOf(snapshot)[^1].Slots is [{ } skin] ? snapshot.Items.Single(item => item.InstanceId == skin) : null;

    private static InventoryItem? WornBy(InventoryStore store) => WornIn(store.Snapshot);

    private static long PartsLeft(InventoryStore store) => store.Snapshot.Items.Where(item => item.GameAssetId == Parts).Sum(item => item.Amount);

    private static OwnedItem PartsStack() => Item("parts", TestCatalog.Real.TechnicalName(Parts)) with { Quantity = 500 };

    private static OwnedItem Item(string id, string type) => new(id, type, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "initial", 0);

    private static OwnedItem Weapon(string? skin = null) =>
        Item(Gun, ItemTechnicalNames.FerroI) with { Skin = skin is null ? null : Worn(Skins.ByIdentity[skin].AssetId) };

    private static OwnedSkin Worn(long skin) => new(Guid.NewGuid().ToString("D"), skin, "worn", 5);

    private static PlayerInventory Inventory(OwnedItem? mainWeapon, params OwnedItem[] stash) => PlayerInventory.Empty with
    {
        Stash = new PlayerStash(TestCatalog.StashContainer, stash),
        Loadout = PlayerInventory.Empty.Loadout with { MainWeapon = mainWeapon },
    };

    private static CarriedItem Record(string id, OwnedSkin? skin) =>
        new(CarriedPlaces.MainWeapon, 0, new InventoryItem(id, GunAsset, 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "initial", 0))
        {
            Skin = skin is null ? null : new InventoryItem(skin.InstanceId, skin.AssetId, 1, [], OwnedItem.FullDurability, OwnedItem.FullDurability, "", "", 0),
        };

    private static RaidResult Result(InventoryStore store, string ticket, CarriedItem weapon) =>
        new(ticket, TestDatabase.UserId, store.Snapshot.Revision, RaidOutcomes.Extracted, [weapon]);

    private InventoryStore Create(PlayerInventory inventory)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        store.Import(inventory, store.Inventory.Revision);
        return store;
    }
}
