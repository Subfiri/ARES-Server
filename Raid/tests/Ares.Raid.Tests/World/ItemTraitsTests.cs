using Ares.Common.Game.Inventory;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Pins the per-item answers the raid gives for every item: held class, mod container, loadout slots, ammunition and quick use.</summary>
public sealed class ItemTraitsTests
{
    private static readonly long[] s_branches = [TestGameData.Loadout.Branches.Backpack, TestGameData.Loadout.Branches.MainWeapon, TestGameData.Loadout.Branches.Shield];

    [Fact]
    public void Held_item_classes_are_the_firearms_hand_items_hooks_healing_items_mines_and_detectors()
    {
        // The firearms of the kinds the raid fires are held.
        Dictionary<ushort, string> expected = TestGameData.Items.Firearms
            .Where(firearm => FirearmNodes.ByScriptClass.ContainsKey(firearm.Value.ScriptClass))
            .ToDictionary(firearm => firearm.Key, firearm => TestGameData.Items.Carried[firearm.Key].ItemClass);
        Assert.Contains(TestGameData.Items.FerroIIndex, expected.Keys);
        foreach ((ushort index, string itemClass) in new Dictionary<ushort, string>
        {
            [TestGameData.Items.RaiderToolIndex] = TestGameData.Items.RaiderTool.ItemClass,
            [TestGameData.Items.UnarmedIndex] = TestGameData.Items.Unarmed.ItemClass,
            [TestGameData.Items.SnapHookIndex] = TestGameData.Items.SnapHook.ItemClass,
            [TestGameData.Items.GrapplingHookIndex] = TestGameData.Items.Carried[TestGameData.Items.GrapplingHookIndex].ItemClass,
        })
        {
            expected[index] = itemClass;
        }

        foreach ((ushort index, HealingItemDefinition item) in TestGameData.Items.HealingItems)
        {
            expected[index] = item.ItemClass;
        }

        foreach ((ushort index, BarricadeDefinition barricade) in TestGameData.Items.Barricades)
        {
            expected[index] = barricade.ItemClass;
        }

        foreach (DeployableZiplineDefinition zipline in TestGameData.Data.Items.DeployableZiplines)
        {
            expected[checked((ushort)TestGameData.Data.Items.ByTechnicalName[zipline.TechnicalName].UsableIndex)] = zipline.ItemClass;
        }

        foreach (ushort index in TestGameData.Items.Mines.Keys)
        {
            expected[index] = TestGameData.Items.Carried[index].ItemClass;
        }

        foreach (DeployableTrapDefinition trap in TestGameData.Data.Items.DeployableTraps)
        {
            expected[checked((ushort)TestGameData.Data.Items.ByTechnicalName[trap.TechnicalName].UsableIndex)] = trap.ItemClass;
        }

        foreach (DoorBlockerDefinition blocker in TestGameData.Data.Items.DoorBlockers)
        {
            expected[checked((ushort)TestGameData.Data.Items.ByTechnicalName[blocker.TechnicalName].UsableIndex)] = blocker.ItemClass;
        }

        foreach (EmperorBeaconDefinition beacon in TestGameData.Data.Items.EmperorBeacons)
        {
            expected[checked((ushort)TestGameData.Data.Items.ByTechnicalName[beacon.TechnicalName].UsableIndex)] = beacon.ItemClass;
        }

        foreach (ThrowableDefinition throwable in TestGameData.Data.Items.Throwables)
        {
            expected[checked((ushort)TestGameData.Data.Items.ByTechnicalName[throwable.TechnicalName].UsableIndex)] = throwable.ItemClass;
        }

        foreach (ushort index in TestGameData.Items.Gadgets.Keys)
        {
            expected[index] = TestGameData.Items.Carried[index].ItemClass;
        }

        foreach (ItemDefinition item in (TestGameData.Data.BuriedLoot?.Detectors ?? []).Select(detector => TestGameData.Data.Items.ByTechnicalName[detector.TechnicalName]))
        {
            expected[checked((ushort)item.UsableIndex)] = item.ItemClass;
        }

        foreach (CameraItemDefinition camera in TestGameData.Data.Items.Cameras)
        {
            expected[checked((ushort)TestGameData.Data.Items.ByTechnicalName[camera.TechnicalName].UsableIndex)] = camera.ItemClass;
        }

        foreach (ItemDefinition item in TestGameData.Data.Items.GadgetItems.Where(gadget => gadget.Descender is not null).Select(gadget => TestGameData.Data.Items.ByTechnicalName[gadget.TechnicalName]))
        {
            expected[checked((ushort)item.UsableIndex)] = item.ItemClass;
        }

        foreach (HealthSprayDefinition spray in TestGameData.Data.Items.HealthSprays)
        {
            expected[checked((ushort)TestGameData.Data.Items.ByTechnicalName[spray.TechnicalName].UsableIndex)] = spray.ItemClass;
        }

        foreach (FlameSprayDefinition spray in TestGameData.Data.Items.FlameSprays)
        {
            expected[checked((ushort)TestGameData.Data.Items.ByTechnicalName[spray.TechnicalName].UsableIndex)] = spray.ItemClass;
        }

        Assert.NotEmpty(TestGameData.Items.HealingItems);
        Assert.NotEmpty(TestGameData.Items.Mines);
        Assert.Equal(expected.OrderBy(entry => entry.Key), TestGameData.Items.HeldItemClasses.OrderBy(entry => entry.Key));
    }

    [Fact]
    public void Hand_item_nodes_name_the_raider_tool_and_empty_hands_by_their_usable_index()
    {
        IReadOnlyDictionary<int, PendulumSlot> state = PawnBlackboardFrames.State(TestGameData.Data, PawnBlackboardFrames.FirstTick, new PawnMotion(default), 0);

        Assert.Equal(TestGameData.Items.RaiderToolIndex, Field(state[HandItemFields.RaiderToolHandle], HandItemFields.RaiderToolAssetField));
        Assert.Equal(TestGameData.Items.UnarmedIndex, Field(state[WeaponProtocol.UnarmedHandle], HandItemFields.UnarmedAssetField));
        return;

        static ulong Field(PendulumSlot node, int field) => PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId!.Value].Fields[field], node.Value);
    }

    [Fact]
    public void Only_carried_weapons_and_shields_get_a_mod_container_of_their_mod_slot_count()
    {
        Dictionary<int, int> modSlots = [];
        foreach (ItemDefinition carried in TestGameData.Items.Definitions.CarriedItems)
        {
            RaidInventory inventory = new(TestGameData.Items, Placed(carried.AssetId));
            foreach (ContainerItem item in inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>())
            {
                if (item.ModContainerId is { } mods)
                {
                    modSlots[item.AssetIndex] = inventory.Containers[mods].Items.Count;
                }
            }
        }

        Assert.Equal(TestGameData.Items.Definitions.CarriedItems.Where(item => item.Category is ItemCategory.Launcher or ItemCategory.Rifle or ItemCategory.Armor)
                .Select(item => (item.UsableIndex, TestGameData.Items.Definitions.ModSlots(item.AssetId).Count)),
            modSlots.OrderBy(entry => entry.Key).Select(entry => (entry.Key, entry.Value)));
        Assert.Equal(3, modSlots[TestGameData.Items.FerroIIndex]);
        Assert.Equal(0, modSlots[TestGameData.Data.Names.LightShield.UsableIndex]);
    }

    [Fact]
    public void Only_carried_weapons_fit_the_firearm_slots_and_only_the_light_shield_the_armor_slot()
    {
        List<(int Item, int Slot)> accepted = [];
        foreach (ItemDefinition usable in TestGameData.Data.Items.All)
        {
            for (int slot = 0; slot < InventoryBlackboard.LoadoutSlotCount; slot++)
            {
                RaidInventory inventory = new(TestGameData.Items, new PlayerLoadout(43, 0, []));
                int loot = inventory.OpenWorldContainer([Item(usable.UsableIndex)], new Dictionary<ushort, double> { [(ushort)usable.UsableIndex] = 0 });
                if (inventory.Apply(ShieldTests.Swap(loot, 0, inventory.Loadout, slot)))
                {
                    accepted.Add((usable.UsableIndex, slot));
                }
            }
        }

        int[] weapons = [.. TestGameData.Items.Definitions.CarriedItems.Where(item => item.Category is ItemCategory.Launcher or ItemCategory.Rifle).Select(item => item.UsableIndex)];
        Assert.Contains(TestGameData.Items.FerroIIndex, weapons);
        (int Item, int Slot)[] expected =
        [
            (TestGameData.Data.Names.LightShield.UsableIndex, InventoryBlackboard.ArmorSlot),
            .. weapons.SelectMany(_ => (int[])[InventoryBlackboard.Firearm1Slot, InventoryBlackboard.Firearm2Slot], (weapon, slot) => (weapon, slot)),
        ];
        Assert.Equal(expected.Order(), accepted.Order());
    }

    [Fact]
    public void Every_firearm_loaded_round_by_round_unloads_them_as_its_own_ammunition_on_extraction()
    {
        List<(int Item, long Ammo, long Rounds)> unloaded = [];
        foreach (ItemDefinition usable in TestGameData.Items.Definitions.CarriedItems)
        {
            RaidInventory inventory = new(TestGameData.Items, new PlayerLoadout(43, 0, []));
            ContainerItem carried = Item(usable.UsableIndex) with { AmmoInClip = 1 };
            int loot = inventory.OpenWorldContainer([carried], new Dictionary<ushort, double> { [(ushort)usable.UsableIndex] = 0 });

            // An item that is only good for its raid comes home as another one, not as ammunition.
            if (TestGameData.Items.OnExtraction(carried) is not null || !Store(inventory, loot))
            {
                continue;
            }

            inventory.CloseWorldContainer();
            IReadOnlyList<CarriedItem> home = inventory.CarriedHome(RaidOutcomes.Extracted, out int lost);
            unloaded.AddRange(home.Where(item => item.Item.GameAssetId != usable.AssetId)
                .Select(added => (usable.UsableIndex, added.Item.GameAssetId, added.Item.Amount)));

            Assert.Equal(0, lost);
        }

        IReadOnlyDictionary<string, FirearmDefinition> firearms = TestGameData.Data.Items.FirearmsByClass;
        Assert.Equal([.. TestGameData.Items.Definitions.CarriedItems.Where(item => firearms.TryGetValue(item.ItemClass, out FirearmDefinition? firearm) && !firearm.OneAmmoReloadsFullClip)
            .Select(item => (item.UsableIndex,TestGameData.Data.Items.ByTechnicalName[firearms[item.ItemClass].AmmoType!].AssetId, 1L))], unloaded);
        Assert.Contains((TestGameData.Items.FerroIIndex, TestGameData.Items.HeavyAmmo.AssetId, 1L), unloaded);
    }

    [Fact]
    public void Only_the_snap_hook_healing_items_mines_detectors_and_gadgets_are_drawn_from_the_belt()
    {
        List<int> quick = [];
        foreach (ItemDefinition usable in TestGameData.Items.Definitions.CarriedItems)
        {
            RaidInventory inventory = new(TestGameData.Items, new PlayerLoadout(43, 0, []));
            ContainerItem item = Item(usable.UsableIndex);
            int loot = inventory.OpenWorldContainer([item], new Dictionary<ushort, double> { [(ushort)usable.UsableIndex] = 0 });
            if (!inventory.Apply(ShieldTests.Swap(loot, 0, inventory.Belt, 0)))
            {
                continue;
            }

            inventory.CloseWorldContainer();
            RaidWeapons weapons = new(inventory, TestGameData.Data);
            Dictionary<Guid, ulong> objects = new() { [item.Id] = 77 };
            weapons.Apply(new WeaponInput(30, 0, 0, 0), objects);
            weapons.Apply(new WeaponInput(40, 0, 77, 1), objects);
            if (weapons.QuickItemRequests > 0)
            {
                quick.Add(usable.UsableIndex);
            }
        }

        Assert.Equal([.. TestGameData.Items.Definitions.CarriedItems.Select(item => item.UsableIndex)
            .Where(index => index == TestGameData.Items.SnapHookIndex || index == TestGameData.Items.GrapplingHookIndex || TestGameData.Items.HealingItems.ContainsKey(checked((ushort)index))
                || TestGameData.Items.Mines.ContainsKey(checked((ushort)index)) || TestGameData.Items.Barricades.ContainsKey(checked((ushort)index)) || TestGameData.Items.Gadgets.ContainsKey(checked((ushort)index)) || TestGameData.Items.Traits.Of(index) is { Beacon: not null } or { Detector: not null } or { Camera: not null } or { Throwable: not null } or { Descender: not null }
                    or { Spray: not null } or { Flame: not null } or { Zipline: not null } or { Trap: not null } or { DoorBlocker: not null })], quick);
    }

    // Moves the loot item into the first loadout, backpack or belt slot that takes it.
    private static bool Store(RaidInventory inventory, int loot) =>
        Enumerable.Range(0, InventoryBlackboard.LoadoutSlotCount).Any(slot => inventory.Apply(ShieldTests.Swap(loot, 0, inventory.Loadout, slot)))
        || inventory.Apply(ShieldTests.Swap(loot, 0, inventory.Backpack, 0))
        || inventory.Apply(ShieldTests.Swap(loot, 0, inventory.Belt, 0));

    private static ContainerItem Item(int usableIndex) => new(checked((ushort)usableIndex), Guid.NewGuid(), 1, 1);

    private static bool AllowedIn(long branch, long asset) => ((SingleItemSlot)TestGameData.Items.Definitions.ByAsset[
        TestGameData.Items.Definitions.Container(TestGameData.Loadout.StandardFrameAssetId, branch).SlotAssetId].SlotConfig!).AllowedSlotAssetIds.Contains(asset);

    // The standard loadout with the item in the first backpack, firearm or armor slot that allows it, with an empty node per mod slot.
    private static PlayerLoadout Placed(long asset)
    {
        PlayerLoadout loadout = InventoryTests.StandardLoadout();
        long branchAsset = s_branches.First(branch => AllowedIn(branch, asset));
        InventoryItem branchNode = loadout.Items.Single(item => TestGameData.Items.Definitions.StandardBranch(item.GameAssetId) == branchAsset);
        InventoryItem container = loadout.Items.Single(item => item.InstanceId == branchNode.Slots[0]);
        string slot = container.Slots[^1];
        InventoryItem[] modSlots = TestGameData.Items.Definitions.ByAsset[asset].SlotConfig is StructuralItemSlots slots
            ? [.. slots.SlotAssetIds.Select(slotAsset => new InventoryItem(Guid.NewGuid().ToString("D"), slotAsset, 1, [], 1, 1, "", "pin", 0))]
            : [];
        InventoryItem owned = new(Guid.NewGuid().ToString("D"), asset, 1, [.. modSlots.Select(modSlot => modSlot.InstanceId)], 1, 1, "", "pin", 0);
        return loadout with { Items = [.. loadout.Items.Select(item => item.InstanceId == slot ? item with { Slots = [owned.InstanceId] } : item), owned, .. modSlots] };
    }
}
