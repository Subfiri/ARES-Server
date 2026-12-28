using Ares.Common.Game.Inventory;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Tests;

/// <summary>
/// Every augment of the game, of every tier: it equips into the frame it selects, that frame's own places and carrying
/// limit apply, and it goes into a raid and comes home still equipped.
/// </summary>
public sealed class EveryAugmentTests : IDisposable
{
    private readonly TestDatabase _database = new();

    private static IEnumerable<string> Augments => TestCatalog.Data.Items.Augments.Select(augment => augment.TechnicalName);

    [Fact]
    public void Every_augment_equips_into_its_own_frame_and_is_put_away()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        foreach (string name in Augments)
        {
            OwnedItem augment = Augment(name);
            store.Import(PlayerInventory.Empty with { Stash = new PlayerStash(TestCatalog.StashContainer, [augment]) }, store.Inventory.Revision);
            long frame = TestCatalog.AugmentFrames[TestCatalog.Asset(name)];

            Assert.True(Equip(store, augment.InstanceId) == 200, name);
            Assert.Equal(augment.InstanceId, store.Inventory.Loadout.Augment?.InstanceId);
            Assert.Equal(frame, SelectedFrame(store));
            Assert.Equal(TestCatalog.Data.Items.AugmentsByTechnicalName[name].MaxWeight, TestCatalog.Definitions.MaximumWeight(TestCatalog.Asset(name)));
            foreach (InventoryArea area in (InventoryArea[])[InventoryArea.Backpack, InventoryArea.QuickUse, InventoryArea.SafePockets])
            {
                Assert.Equal(TestCatalog.Definitions.ContainerSlots(frame, Branch(area)), TestCatalog.Real.LoadoutCapacity(store.Inventory.Loadout, area));
            }

            // Every place of the frame is served, the Auxiliary grenade place of the tiers above 1 included.
            InventoryItem selected = SelectedFrameItem(store);
            Assert.Equal(((StructuralItemSlots)TestCatalog.Definitions.ByAsset[frame].SlotConfig!).SlotAssetIds.Count, selected.Slots.Count);
            IReadOnlyList<long> extra = TestCatalog.Definitions.ExtraBranches(frame);
            int expectedAux = extra.Count > 0 ? TestCatalog.Definitions.ContainerSlots(frame, extra[0]) : 0;
            Assert.Equal(expectedAux, TestCatalog.Real.LoadoutCapacity(store.Inventory.Loadout, InventoryArea.Auxiliary));

            Assert.True(PutAway(store, augment.InstanceId) == 200, name);
            Assert.Null(store.Inventory.Loadout.Augment);
            Assert.Equal(TestCatalog.StandardFrame, SelectedFrame(store));
        }
    }

    [Fact]
    public void Every_augment_goes_into_a_raid_and_comes_home_equipped()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        foreach (string name in Augments)
        {
            OwnedItem augment = Augment(name);
            store.Import(PlayerInventory.Empty with { Loadout = PlayerInventory.Empty.Loadout with { Augment = augment } }, store.Inventory.Revision);
            long frame = TestCatalog.AugmentFrames[TestCatalog.Asset(name)];
            string ticket = Guid.NewGuid().ToString("D");

            PlayerLoadout loadout = store.Reserve(ticket);
            Assert.Contains(loadout.Items, item => item.InstanceId == augment.InstanceId);
            Assert.Contains(loadout.Items, item => item.GameAssetId == frame);
            Assert.DoesNotContain(loadout.Items, item => item.GameAssetId == TestCatalog.StandardFrame);

            // The raid reports the augment home in its own place, as it does for every equipped item.
            InventoryItem brought = loadout.Items.Single(item => item.InstanceId == augment.InstanceId);
            RaidResult result = new(ticket, TestDatabase.UserId, store.Snapshot.Revision, RaidOutcomes.Extracted,
                [new CarriedItem(CarriedPlaces.Augment, 0, brought)]);
            Assert.True(store.Settle(result, DateTimeOffset.UnixEpoch) == RaidSettlement.Saved, name);
            Assert.Equal(augment.InstanceId, store.Inventory.Loadout.Augment?.InstanceId);
            Assert.Equal(frame, SelectedFrame(store));
        }
    }

    [Fact]
    public void Host_refuses_a_loadout_move_that_exceeds_the_raid_container_or_slot_limit()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        (long gunAsset, _) = TestCatalog.Definitions.CarriedItems
            .Where(item => item.Category == ItemCategory.Rifle)
            .Select(item => (item.AssetId, Slots: TestCatalog.Definitions.ByAsset[item.AssetId].SlotConfig is StructuralItemSlots modSlots ? modSlots.SlotAssetIds.Count : 0))
            .MaxBy(item => item.Slots);
        string gunType = TestCatalog.Real.TechnicalName(gunAsset);

        OwnedItem augment = Augment("DA_Item_Augment_Looting_T2");
        int backpackSlots = TestCatalog.Definitions.ContainerSlots(TestCatalog.AugmentFrames[TestCatalog.Asset(augment.Type)], TestCatalog.Branches.Backpack);
        OwnedItem[] backpackGuns = [.. Enumerable.Range(0, backpackSlots - 1).Select(slot => Weapon(slot))];
        OwnedItem extraGun = Weapon();
        store.Import(PlayerInventory.Empty with
        {
            Stash = new PlayerStash(TestCatalog.StashContainer, [extraGun]),
            Loadout = new PlayerLoadoutState(augment, null, Weapon(), Weapon(),
                new PlayerItemContainer(backpackGuns),
                new PlayerItemContainer([]),
                new PlayerItemContainer([])),
        }, store.Inventory.Revision);

        InventoryItem backpackNode = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.Branches.Backpack);
        string targetSlot = backpackNode.Slots[0];
        int status = Move(store, extraGun.InstanceId, targetSlot);
        Assert.Equal(400, status);
        return;

        OwnedItem Weapon(int? slot = null) => new(Guid.NewGuid().ToString("D"), gunType, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "initial", 0) { Slot = slot };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Safe_pocket_items_of_a_lost_raid_come_home_without_the_augment_that_held_them(bool stashFull)
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        int kept = TestCatalog.Definitions.ContainerSlots(TestCatalog.StandardFrame, TestCatalog.Branches.SafePockets);
        string[] larger = [.. Augments.Where(name => Pockets(name) > kept)];
        Assert.NotEmpty(larger);
        foreach (string name in larger)
        {
            OwnedItem[] ducks = [.. Enumerable.Range(0, Pockets(name)).Select(slot => Duck() with { Slot = slot })];
            PlayerStash stash = new(TestCatalog.StashContainer, []);
            int stashSlots = TestCatalog.Real.StashCapacity(stash);
            store.Import(PlayerInventory.Empty with
            {
                Stash = stash with { Items = [.. Enumerable.Range(0, stashFull ? stashSlots : 0).Select(_ => Duck())] },
                Loadout = PlayerInventory.Empty.Loadout with { Augment = Augment(name), SafePockets = new PlayerItemContainer(ducks) },
            }, store.Inventory.Revision);
            string ticket = Guid.NewGuid().ToString("D");
            PlayerLoadout loadout = store.Reserve(ticket);
            RaidResult result = new(ticket, TestDatabase.UserId, loadout.Revision, RaidOutcomes.Lost,
                [.. ducks.Select(duck => new CarriedItem(CarriedPlaces.SafePockets, duck.Slot!.Value, loadout.Items.Single(item => item.InstanceId == duck.InstanceId)))]);

            Assert.True(store.Settle(result, DateTimeOffset.UnixEpoch) == RaidSettlement.Saved, name);

            PlayerInventory after = store.Inventory;
            Assert.Null(after.Loadout.Augment);
            Assert.Equal(ducks.Take(kept).Select(duck => duck.InstanceId), after.Loadout.SafePockets.Items.Select(item => item.InstanceId));
            IEnumerable<OwnedItem> moved = stashFull ? after.Loadout.Backpack.Items : after.Stash.Items;
            Assert.Equal(ducks.Skip(kept).Select(duck => duck.InstanceId), moved.Select(item => item.InstanceId));
            Assert.Equal(stashFull ? stashSlots : ducks.Length - kept, after.Stash.Items.Count);
        }

        return;

        static int Pockets(string name) =>
            TestCatalog.Definitions.ContainerSlots(TestCatalog.AugmentFrames[TestCatalog.Asset(name)], TestCatalog.Branches.SafePockets);

        static OwnedItem Duck() => new(Guid.NewGuid().ToString("D"), ItemTechnicalNames.RubberDuck, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "initial", 0);
    }

    [Fact]
    public void Every_augment_auxiliary_slot_holds_allowed_items_and_persists_through_raid()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        string[] withAux = [.. Augments.Where(name => TestCatalog.Definitions.ExtraBranches(TestCatalog.AugmentFrames[TestCatalog.Asset(name)]).Count > 0)];
        Assert.NotEmpty(withAux);

        foreach (string name in withAux)
        {
            long frame = TestCatalog.AugmentFrames[TestCatalog.Asset(name)];
            long auxBranch = TestCatalog.Definitions.ExtraBranches(frame)[0];
            ItemSlotArray auxLayout = TestCatalog.Definitions.Container(frame, auxBranch);
            SingleItemSlot auxSlotDef = (SingleItemSlot)TestCatalog.Definitions.ByAsset[auxLayout.SlotAssetId].SlotConfig!;
            long allowedAsset = auxSlotDef.AllowedSlotAssetIds.First(TestCatalog.Definitions.SupportsCarriedItem);
            string allowedType = TestCatalog.Real.TechnicalName(allowedAsset);

            OwnedItem augment = Augment(name);
            OwnedItem grenade = new(Guid.NewGuid().ToString("D"), allowedType, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "initial", 0);
            OwnedItem metal = new(Guid.NewGuid().ToString("D"), ItemTechnicalNames.MetalParts, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "initial", 0);
            store.Import(PlayerInventory.Empty with
            {
                Stash = new PlayerStash(TestCatalog.StashContainer, [grenade, metal]),
                Loadout = PlayerInventory.Empty.Loadout with { Augment = augment },
            }, store.Inventory.Revision);

            // Locate the selected frame's Auxiliary slot 0 in the snapshot.
            IReadOnlyList<InventoryItem> items = store.Snapshot.Items;
            InventoryItem frameItem = items.Single(item => item.InstanceId == items.Single(node => node.GameAssetId == TestCatalog.FrameSlot).Slots[0]);
            InventoryItem auxBranchNode = items.Single(item => frameItem.Slots.Contains(item.InstanceId) && item.GameAssetId == auxBranch);
            InventoryItem auxContainerNode = items.Single(item => item.InstanceId == auxBranchNode.Slots[0]);
            string auxSlotId = auxContainerNode.Slots[0];

            // Disallowed items are rejected; allowed items move into Auxiliary.
            Assert.DoesNotContain(TestCatalog.Asset(ItemTechnicalNames.MetalParts), auxSlotDef.AllowedSlotAssetIds);
            Assert.Equal(400, Move(store, metal.InstanceId, auxSlotId));
            Assert.Equal(200, Move(store, grenade.InstanceId, auxSlotId));
            Assert.Equal(grenade.InstanceId, store.Inventory.Loadout.Auxiliary.Items.Single().InstanceId);
            Assert.Equal(0, store.Inventory.Loadout.Auxiliary.Items.Single().Slot);

            // Auxiliary item is reserved in the raid handoff and comes home on extraction.
            string ticket = Guid.NewGuid().ToString("D");
            PlayerLoadout loadout = store.Reserve(ticket);
            Assert.Contains(loadout.Items, item => item.InstanceId == grenade.InstanceId);

            InventoryItem broughtAug = loadout.Items.Single(item => item.InstanceId == augment.InstanceId);
            InventoryItem broughtGrenade = loadout.Items.Single(item => item.InstanceId == grenade.InstanceId);
            RaidResult extracted = new(ticket, TestDatabase.UserId, store.Snapshot.Revision, RaidOutcomes.Extracted,
                [new CarriedItem(CarriedPlaces.Augment, 0, broughtAug), new CarriedItem(CarriedPlaces.Auxiliary, 0, broughtGrenade)]);
            Assert.Equal(RaidSettlement.Saved, store.Settle(extracted, DateTimeOffset.UnixEpoch));
            Assert.Equal(grenade.InstanceId, store.Inventory.Loadout.Auxiliary.Items.Single().InstanceId);

            // On a lost raid, Auxiliary items are lost.
            string lostTicket = Guid.NewGuid().ToString("D");
            PlayerLoadout lostLoadout = store.Reserve(lostTicket);
            RaidResult lost = new(lostTicket, TestDatabase.UserId, lostLoadout.Revision, RaidOutcomes.Lost, []);
            Assert.Equal(RaidSettlement.Saved, store.Settle(lost, DateTimeOffset.UnixEpoch));
            Assert.Empty(store.Inventory.Loadout.Auxiliary.Items);
        }
    }

    [Fact]
    public void Removing_or_swapping_augment_with_item_in_auxiliary_slot_requires_moving_it_out()
    {
        InventoryStore store = new(_database.Store, TestDatabase.UserId, TestCatalog.Real);
        string withAuxName = Augments.First(name => TestCatalog.Definitions.ExtraBranches(TestCatalog.AugmentFrames[TestCatalog.Asset(name)]).Count > 0);
        string withoutAuxName = Augments.First(name => TestCatalog.Definitions.ExtraBranches(TestCatalog.AugmentFrames[TestCatalog.Asset(name)]).Count == 0);
        long frame = TestCatalog.AugmentFrames[TestCatalog.Asset(withAuxName)];
        long auxBranch = TestCatalog.Definitions.ExtraBranches(frame)[0];
        ItemSlotArray auxLayout = TestCatalog.Definitions.Container(frame, auxBranch);
        SingleItemSlot auxSlotDef = (SingleItemSlot)TestCatalog.Definitions.ByAsset[auxLayout.SlotAssetId].SlotConfig!;
        string allowedType = TestCatalog.Real.TechnicalName(auxSlotDef.AllowedSlotAssetIds.First(TestCatalog.Definitions.SupportsCarriedItem));

        OwnedItem augWithAux = Augment(withAuxName);
        OwnedItem augWithoutAux = Augment(withoutAuxName);
        OwnedItem grenade = new(Guid.NewGuid().ToString("D"), allowedType, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "initial", 0);
        store.Import(PlayerInventory.Empty with
        {
            Stash = new PlayerStash(TestCatalog.StashContainer, [augWithoutAux, grenade]),
            Loadout = PlayerInventory.Empty.Loadout with { Augment = augWithAux },
        }, store.Inventory.Revision);

        IReadOnlyList<InventoryItem> items = store.Snapshot.Items;
        InventoryItem frameItem = items.Single(item => item.InstanceId == items.Single(node => node.GameAssetId == TestCatalog.FrameSlot).Slots[0]);
        InventoryItem auxBranchNode = items.Single(item => frameItem.Slots.Contains(item.InstanceId) && item.GameAssetId == auxBranch);
        string auxSlotId = items.Single(item => item.InstanceId == auxBranchNode.Slots[0]).Slots[0];
        Assert.Equal(200, Move(store, grenade.InstanceId, auxSlotId));

        // Taking off the augment alone leaves the Auxiliary item without a container, so it is refused.
        Assert.Equal(400, PutAway(store, augWithAux.InstanceId));
        Assert.Equal(augWithAux.InstanceId, store.Inventory.Loadout.Augment?.InstanceId);
        Assert.Equal(grenade.InstanceId, store.Inventory.Loadout.Auxiliary.Items.Single().InstanceId);

        // Swapping to an augment without an Auxiliary slot alone is also refused.
        string augmentSlotId = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.AugmentContentSlot).InstanceId;
        string stashSlotId = store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0];
        int swapAlone = store.Commit(new InventoryOperationsRequest([
            new SetItemParents(augWithAux.InstanceId, [stashSlotId]),
            new SetItemParents(augWithoutAux.InstanceId, [augmentSlotId]),
        ], Guid.NewGuid().ToString("D")), DateTimeOffset.UnixEpoch).StatusCode;
        Assert.Equal(400, swapAlone);
        Assert.Equal(augWithAux.InstanceId, store.Inventory.Loadout.Augment?.InstanceId);
        Assert.Equal(grenade.InstanceId, store.Inventory.Loadout.Auxiliary.Items.Single().InstanceId);

        // Moving the grenade out to stash in the same batch as removing the augment succeeds.
        int removeBoth = store.Commit(new InventoryOperationsRequest([
            new SetItemParents(grenade.InstanceId, [stashSlotId]),
            new SetItemParents(augWithAux.InstanceId, [stashSlotId]),
        ], Guid.NewGuid().ToString("D")), DateTimeOffset.UnixEpoch).StatusCode;
        Assert.Equal(200, removeBoth);
        Assert.Null(store.Inventory.Loadout.Augment);
        Assert.Empty(store.Inventory.Loadout.Auxiliary.Items);
        Assert.Contains(store.Inventory.Stash.Items, item => item.InstanceId == grenade.InstanceId);
    }

    private static OwnedItem Augment(string type) => new(Guid.NewGuid().ToString("D"), type, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, "initial", 0);

    private static long Branch(InventoryArea area) => area switch
    {
        InventoryArea.Backpack => TestCatalog.Branches.Backpack,
        InventoryArea.QuickUse => TestCatalog.Branches.QuickUse,
        _ => TestCatalog.Branches.SafePockets,
    };

    private static InventoryItem SelectedFrameItem(InventoryStore store)
    {
        // The store builds a new snapshot at every read, so one is read for both lookups.
        IReadOnlyList<InventoryItem> items = store.Snapshot.Items;
        string frameId = items.Single(item => item.GameAssetId == TestCatalog.FrameSlot).Slots[0];
        return items.Single(item => item.InstanceId == frameId);
    }

    private static long SelectedFrame(InventoryStore store) => SelectedFrameItem(store).GameAssetId;

    private static int Equip(InventoryStore store, string augment) => Move(store, augment,
        store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.AugmentContentSlot).InstanceId);

    private static int PutAway(InventoryStore store, string augment) => Move(store, augment,
        store.Snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0]);

    private static int Move(InventoryStore store, string item, string slot) =>
        store.Commit(new InventoryOperationsRequest([new SetItemParents(item, [slot])], Guid.NewGuid().ToString("D")), DateTimeOffset.UnixEpoch).StatusCode;

    public void Dispose() => _database.Dispose();
}
