using Ares.Common.Game.Inventory;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Tests;

/// <summary>Every firearm of the game, at each of its tiers, in the menu inventory and on its way into a raid and home, and where its ammunition comes from.</summary>
public sealed class EveryFirearmTests : IDisposable
{
    private readonly TestDatabase _database = new();

    // Every firearm at each of its tiers, by technical name.
    private static IEnumerable<string> Firearms => Weapons.SelectMany(weapon => weapon.QualityAssetIds.Count > 0 ? weapon.QualityAssetIds : [weapon.AssetId])
        .Select(TestCatalog.Real.TechnicalName);

    private static IEnumerable<ItemDefinition> Weapons => TestCatalog.Data.Items.All.Where(item => TestCatalog.Data.Items.FirearmsByClass.ContainsKey(item.ItemClass));

    [Fact]
    public void Every_firearm_is_equipped_in_either_weapon_slot_and_put_away()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        foreach (string firearm in Firearms)
        {
            OwnedItem gun = Gun(firearm);
            store.Import(PlayerInventory.Empty with { Stash = new PlayerStash(TestCatalog.StashContainer, [gun]) }, store.Inventory.Revision);

            Assert.True(Move(store, TestCatalog.Branches.MainWeapon) == 200, firearm);
            Assert.Equal(gun.InstanceId, store.Inventory.Loadout.MainWeapon?.InstanceId);
            Assert.True(Move(store, TestCatalog.Branches.SecondaryWeapon) == 200, firearm);
            PlayerLoadoutState loadout = store.Inventory.Loadout;
            Assert.Equal((null, gun.InstanceId), (loadout.MainWeapon, loadout.SecondaryWeapon?.InstanceId));
            Assert.True(Move(store, TestCatalog.Branches.Backpack) == 200, firearm);
            Assert.Equal(gun.Durability, Assert.Single(store.Inventory.Loadout.Backpack.Items).Durability);
        }
    }

    [Fact]
    public void Every_firearm_goes_into_a_raid_and_comes_home_with_its_wear()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        foreach (string firearm in Firearms)
        {
            OwnedItem gun = Gun(firearm);
            store.Import(PlayerInventory.Empty with { Loadout = PlayerInventory.Empty.Loadout with { MainWeapon = gun } }, store.Inventory.Revision);
            string ticket = Guid.NewGuid().ToString("D");
            InventoryItem brought = store.Reserve(ticket).Items.Single(item => item.InstanceId == gun.InstanceId);
            Assert.Equal((TestCatalog.Asset(firearm), gun.Durability), (brought.GameAssetId, brought.Durability));

            RaidResult result = new(ticket, TestDatabase.UserId, store.Snapshot.Revision, RaidOutcomes.Extracted,
                [new CarriedItem(CarriedPlaces.SecondaryWeapon, 0, brought with { Slots = [], Durability = .25 })]);
            Assert.True(store.Settle(result, DateTimeOffset.UnixEpoch) == RaidSettlement.Saved, firearm);

            OwnedItem home = store.Inventory.Loadout.SecondaryWeapon!;
            Assert.Equal((gun.InstanceId, firearm, .25), (home.InstanceId, home.Type, home.Durability));
        }
    }

    [Fact]
    public void Every_firearm_and_its_ammunition_can_be_crafted_or_made_from_one_that_can()
    {
        HashSet<long> made = [.. TestCatalog.Content.WorkshopOffers.SelectMany(offer => offer.RewardPackage.RewardedItems).Select(reward => reward.GameAssetId)];
        for (int known = 0; known < made.Count;)
        {
            known = made.Count;
            made.UnionWith(
            [
                .. TestCatalog.Content.ItemUpgrades.Values.Where(item => made.Contains(item.GameAssetId)).SelectMany(item => item.Upgrades)
                    .Select(upgrade => upgrade.NextItemGameAssetId),
            ]);
        }

        Assert.All(Firearms, firearm => Assert.Contains(TestCatalog.Asset(firearm), made));
        Assert.All(Weapons, weapon => Assert.Contains(TestCatalog.Asset(TestCatalog.Data.Items.FirearmsByClass[weapon.ItemClass].AmmoType!), made));
    }

    private static OwnedItem Gun(string type) => new(Guid.NewGuid().ToString("D"), type, 1, .65, OwnedItem.FullDurability, "initial", 0);

    // Moves the only item into the first slot of a branch of the standard frame.
    private static int Move(InventoryStore store, long branchAsset)
    {
        InventorySnapshot snapshot = store.Snapshot;
        string gun = snapshot.Items.Single(item => TestCatalog.Data.Items.ByAssetId.TryGetValue(item.GameAssetId, out ItemDefinition? known)
            && TestCatalog.Data.Items.FirearmsByClass.ContainsKey(known.ItemClass)).InstanceId;
        string frameId = snapshot.Items.Single(item => item.GameAssetId == TestCatalog.FrameSlot).Slots[0];
        InventoryItem frame = snapshot.Items.Single(item => item.InstanceId == frameId);
        InventoryItem branch = snapshot.Items.Single(item => frame.Slots.Contains(item.InstanceId) && TestCatalog.Definitions.StandardBranch(item.GameAssetId) == branchAsset);
        string slot = snapshot.Items.Single(item => item.InstanceId == branch.Slots[0]).Slots[0];
        return store.Commit(new InventoryOperationsRequest([new SetItemParents(gun, [slot])], Guid.NewGuid().ToString("D")), DateTimeOffset.UnixEpoch).StatusCode;
    }

    public void Dispose() => _database.Dispose();
}
