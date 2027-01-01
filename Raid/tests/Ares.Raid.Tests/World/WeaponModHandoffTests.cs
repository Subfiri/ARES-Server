using Ares.Common.Game.Inventory;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>
/// The raid handoff of a weapon with an installed mod: the raid parses the mod out of the loadout tree, carries it in
/// the weapon's mod container, fires with its stats, and reports the layout home.
/// </summary>
public sealed class WeaponModHandoffTests
{
    [Fact]
    public void A_modded_weapon_enters_the_raid_with_its_mod_and_carries_it_home()
    {
        (PlayerLoadout loadout, string weaponId, string modId, long modAsset, int modSlot) = ModdedLoadout();
        ScriptedPlayer session = new(loadout: loadout);
        session.Possess();

        RaidInventory inventory = session.Member.Inventory;
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        Assert.Equal(Guid.Parse(weaponId), gun.Id);
        int container = gun.ModContainerId!.Value;
        ContainerItem mod = Assert.IsType<ContainerItem>(inventory.Containers[container].Items[modSlot]);
        Assert.Equal(Guid.Parse(modId), mod.Id);
        Assert.Equal(TestGameData.Items.Definitions.UsableIndex(modAsset), mod.AssetIndex);

        // The gun fires with the mod's stats, not the bare firearm's.
        WeaponModDefinition definition = TestGameData.Items.WeaponMods[mod.AssetIndex];
        FirearmStats plain = FirearmStats.Of(TestGameData.Items.Firearms[gun.AssetIndex], 0, []);
        FirearmStats expected = FirearmStats.Of(TestGameData.Items.Firearms[gun.AssetIndex], 0, [definition]);
        Assert.NotEqual(Values(plain), Values(expected));
        Assert.Equal(Values(expected), Values(inventory.Firearm(gun)!));

        // An installed mod adds its own weight to the same loadout without it.
        double modWeight = TestGameData.Items.Definitions.ItemWeight(modAsset);
        Assert.True(modWeight > 0);
        Assert.Equal(new RaidInventory(TestGameData.Items, WeaponTests.WithWeapons()).Weight + modWeight, inventory.Weight, precision: 9);

        IReadOnlyList<CarriedItem> carried = inventory.CarriedHome(RaidOutcomes.Extracted, out _);
        CarriedItem home = Assert.Single(carried, item => item.Place == CarriedPlaces.MainWeapon);
        Assert.Equal(weaponId, home.Item.InstanceId);
        CarriedMod reported = Assert.Single(home.Mods);
        Assert.Equal(modSlot, reported.Slot);
        Assert.Equal(modId, reported.Item.InstanceId);
        Assert.Equal(modAsset, reported.Item.GameAssetId);
        Assert.Equal(0.8, reported.Item.Durability);
        Assert.Equal(1, reported.Item.MaxDurability);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_dropped_modded_weapon_keeps_its_mods_for_whoever_picks_it_up(bool samePlayer)
    {
        (PlayerLoadout loadout, string weaponId, string modId, long modAsset, int modSlot) = ModdedLoadout();
        ScriptedPlayer session = new(loadout: loadout);
        RaidInventory dropper = session.Member.Inventory;
        double full = dropper.Weight;
        RaidInventory bare = new(TestGameData.Items, WeaponTests.WithWeapons());
        FirearmStats stats = dropper.Firearm(dropper.Containers[dropper.Loadout].Items[InventoryBlackboard.Firearm1Slot]!)!;

        WorldPickup pickup = Drop(session, dropper);
        Assert.True(bare.Apply(DropOf(bare)));
        Assert.Equal(bare.Weight, dropper.Weight, precision: 9);
        Assert.Empty(ModsIn(dropper));
        Assert.Equal(modId, Assert.Single(pickup.Item.Mods!.OfType<ContainerItem>()).Id.ToString("D"));

        RaidInventory picker = samePlayer ? dropper : new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout());
        double before = picker.Weight;
        int containers = picker.Containers.Count;
        Assert.Equal(1, session.Raid.Pickups.PickUp(pickup.Index, 42, picker, 1, 1));
        Assert.Equal(0, session.Raid.Pickups.PickUp(pickup.Index, 43, picker, 1, 1));
        Assert.Equal(before + full - bare.Weight, picker.Weight, precision: 9);
        Assert.Equal(samePlayer ? containers : containers + 1, picker.Containers.Count);
        ContainerItem held = Assert.Single(picker.Containers[picker.Loadout].Items.OfType<ContainerItem>(), item => item.Id.ToString("D") == weaponId);
        Assert.Null(held.Mods);
        Assert.Equal(Values(stats), Values(picker.Firearm(held)!));
        _ = ItemContainerState.Encode(picker.Containers);

        CarriedMod mod = Assert.Single(ModsIn(picker));
        Assert.Equal((modSlot, modId, modAsset), (mod.Slot, mod.Item.InstanceId, mod.Item.GameAssetId));
        Assert.Equal(0.8, mod.Item.Durability / mod.Item.MaxDurability, precision: 9);
        if (!samePlayer)
        {
            Assert.Empty(ModsIn(dropper));
        }
    }

    [Fact]
    public void Two_weapons_that_change_places_with_the_ground_keep_their_own_mods()
    {
        (PlayerLoadout loadout, string weaponId, string modId, _, _) = ModdedLoadout();
        ScriptedPlayer session = new(loadout: loadout);
        RaidInventory first = session.Member.Inventory;
        (PlayerLoadout otherLoadout, string otherWeapon, string otherMod, _, _) = ModdedLoadout();
        RaidInventory second = new(TestGameData.Items, otherLoadout);
        Assert.NotEqual(modId, otherMod);

        for (int round = 0; round < 3; round++)
        {
            RaidInventory holder = round % 2 == 0 ? first : second;
            RaidInventory other = round % 2 == 0 ? second : first;
            WorldPickup mine = Drop(session, holder);
            WorldPickup theirs = Drop(session, other);
            Assert.Equal(1, session.Raid.Pickups.PickUp(mine.Index, 42, other, 1, 1));
            Assert.Equal(1, session.Raid.Pickups.PickUp(theirs.Index, 43, holder, 1, 1));
            // Each goes into the slot the other one left.
            Assert.Equal((theirs.Item.Id.ToString("D"), mine.Item.Id.ToString("D")), (MainWeapon(holder).Weapon, MainWeapon(other).Weapon));
        }

        // Three exchanges: each holds the other's weapon, with the mod that came on it.
        Assert.Equal((otherWeapon, otherMod), MainWeapon(first));
        Assert.Equal((weaponId, modId), MainWeapon(second));
    }

    [Fact]
    public void A_modded_weapon_left_in_a_container_keeps_its_mods_for_the_next_player()
    {
        (PlayerLoadout loadout, string weaponId, string modId, _, _) = ModdedLoadout();
        RaidInventory owner = new(TestGameData.Items, loadout);
        LootStates states = new ScriptedPlayer().Raid.LootStates;
        PlayerBody body = new(0, [], 0);
        foreach (bool onBody in (bool[])[false, true])
        {
            int loot = owner.OpenWorldContainer([null], TestGameData.Items.UnitWeights);
            Assert.True(owner.Apply(ShieldTests.Swap(owner.Loadout, InventoryBlackboard.Firearm1Slot, loot, 0)));
            IReadOnlyList<ContainerItem?> left = owner.CloseWorldContainer();
            Assert.Empty(ModsIn(owner));
            if (onBody)
            {
                Assert.True(body.TryOpen(42, 1, 1));
                body.Close(42, left);
                left = body.Items;
            }
            else
            {
                states.Store(0, left);
                left = states.Items(0);
            }

            // Looked at and left there by one player, then taken by another.
            RaidInventory passer = new(TestGameData.Items, InventoryTests.StandardLoadout());
            passer.OpenWorldContainer(left, TestGameData.Items.UnitWeights);
            left = passer.CloseWorldContainer();
            Assert.Empty(ModsIn(passer));
            RaidInventory next = new(TestGameData.Items, InventoryTests.StandardLoadout());
            loot = next.OpenWorldContainer(left, TestGameData.Items.UnitWeights);
            int free = next.Containers[next.Backpack].Items.ToList().FindIndex(item => item is null);
            Assert.True(next.Apply(ShieldTests.Swap(loot, 0, next.Backpack, free)));
            Assert.Null(Assert.Single(next.CloseWorldContainer()));
            Assert.Equal(modId, Assert.Single(ModsIn(next)).Item.InstanceId);
            Assert.Equal(weaponId, Assert.Single(next.CarriedHome(RaidOutcomes.Extracted), item => item.Mods.Count > 0).Item.InstanceId);
            owner = new RaidInventory(TestGameData.Items, loadout);
        }
    }

    [Fact]
    public void A_dead_raiders_body_keeps_installed_mods_on_a_picked_up_weapon()
    {
        (PlayerLoadout loadout, string weaponId, string modId, _, int modSlot) = ModdedLoadout();
        ScriptedPlayer session = new(loadout: loadout);
        WorldPickup pickup = Drop(session, session.Member.Inventory);
        RaidInventory dead = new(TestGameData.Items, InventoryTests.StandardLoadout());
        Assert.Equal(1, session.Raid.Pickups.PickUp(pickup.Index, 42, dead, 1, 1));

        IReadOnlyList<ContainerItem> body = dead.DeathDrops(TestGameData.Data.PlayerDowned, TestGameData.Data.Items, keepSafePocket: true);

        // Installed mods stay on the weapon in their slot rather than lying on the body as separate items.
        ContainerItem bodyGun = Assert.Single(body, item => item.Id.ToString("D") == weaponId);
        Assert.Equal(modId, bodyGun.Mods![modSlot]!.Id.ToString("D"));
        Assert.DoesNotContain(body, item => item.Id.ToString("D") == modId);
        Assert.Empty(dead.CarriedHome(RaidOutcomes.Lost));

        // Looting the weapon off the body moves the weapon with its mod still installed.
        RaidInventory looter = new(TestGameData.Items, InventoryTests.StandardLoadout());
        int loot = looter.OpenWorldContainer([.. body], TestGameData.Items.UnitWeights);
        int slot = Enumerable.Range(0, looter.LootItems.Count).First(i => looter.LootItems[i]?.Id.ToString("D") == weaponId);
        int free = looter.Containers[looter.Backpack].Items.ToList().FindIndex(item => item is null);
        Assert.True(looter.Apply(ShieldTests.Swap(loot, slot, looter.Backpack, free)));
        IReadOnlyList<ContainerItem?> left = looter.CloseWorldContainer();

        Assert.DoesNotContain(left, item => item?.Id.ToString("D") == modId);
        Assert.Equal(modId, Assert.Single(ModsIn(looter)).Item.InstanceId);
        CarriedItem home = Assert.Single(looter.CarriedHome(RaidOutcomes.Extracted), item => item.Mods.Count > 0);
        Assert.Equal(weaponId, home.Item.InstanceId);
        Assert.Equal(modSlot, Assert.Single(home.Mods).Slot);
    }

    [Fact]
    public void A_modded_weapon_in_an_open_world_container_does_not_count_until_it_is_taken_back()
    {
        RaidInventory inventory = new(TestGameData.Items, ModdedLoadout().Loadout);
        RaidInventory bare = new(TestGameData.Items, WeaponTests.WithWeapons());
        double carried = inventory.Weight;
        int loot = inventory.OpenWorldContainer([null], TestGameData.Items.UnitWeights);
        Assert.Equal(loot, bare.OpenWorldContainer([null], TestGameData.Items.UnitWeights));

        InventoryCommand away = ShieldTests.Swap(inventory.Loadout, InventoryBlackboard.Firearm1Slot, loot, 0);
        Assert.True(inventory.Apply(away));
        Assert.True(bare.Apply(away));
        Assert.Equal(bare.Weight, inventory.Weight, precision: 9);

        Assert.True(inventory.Apply(ShieldTests.Swap(loot, 0, inventory.Loadout, InventoryBlackboard.Firearm1Slot)));
        Assert.Equal(carried, inventory.Weight, precision: 9);
        Assert.Single(Assert.Single(inventory.CarriedHome(RaidOutcomes.Extracted), item => item.Place == CarriedPlaces.MainWeapon).Mods);
    }

    [Fact]
    public void A_dropped_modded_weapon_replicates_its_mod_visual_indices_and_a_bare_weapon_omits_them()
    {
        (PlayerLoadout loadout, _, _, _, _) = ModdedLoadout();
        ScriptedPlayer moddedSession = new(loadout: loadout);
        RaidInventory moddedInventory = moddedSession.Member.Inventory;
        ContainerItem gun = moddedInventory.Containers[moddedInventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        IReadOnlyList<byte> expectedIndices = moddedInventory.ModStates(gun);

        WorldPickup moddedPickup = Drop(moddedSession, moddedInventory);
        PickupProperties moddedProps = DecodeOpen(moddedSession, moddedPickup);
        Assert.Equal(expectedIndices, moddedProps.ModVisualIndices);

        ScriptedPlayer bareSession = new(loadout: WeaponTests.WithWeapons());
        WorldPickup barePickup = Drop(bareSession, bareSession.Member.Inventory);
        PickupProperties bareProps = DecodeOpen(bareSession, barePickup);
        Assert.Null(bareProps.ModVisualIndices);
    }

    private static PickupProperties DecodeOpen(ScriptedPlayer session, WorldPickup pickup)
    {
        ChannelBunch open = session.Raid.Pickups.OpenBunch(pickup, 20, 1);
        BitReader reader = new(open.Payload, open.PayloadBits);
        MustMapGuids.Read(reader);
        NetGuid.Read(reader);
        NetGuid.Read(reader);
        NetGuid.Read(reader);
        reader.ReadBit();
        reader.ReadBit();
        for (int axis = 0; axis < 3; axis++)
        {
            reader.ReadBits(64);
        }

        if (reader.ReadBit())
        {
            for (int axis = 0; axis < 3; axis++)
            {
                _ = reader.ReadBit() ? reader.ReadBits(16) : 0;
            }
        }

        reader.ReadBit();
        reader.ReadBit();
        ActorContentBlock block = ActorContentBlock.Read(reader);
        Dictionary<ulong, string> objects = new() { [pickup.DataAsset] = Pickups.DataAssetClass };
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole, KnownEnums.ItemSources], objects));
        return PickupProperties.FromValues(codec.Decode(new PropertyLayout(GameReplication.Catalog, Pickups.ActorClass), block, swapActorRoles: false));
    }

    [Fact]
    public void Every_quality_of_a_weapon_has_the_mod_slots_of_its_mod_container()
    {
        LoadoutDefinitions definitions = TestGameData.Items.Definitions;
        Assert.All(definitions.All.Where(item => item.SlotConfig is StructuralItemSlots && definitions.SupportsCarriedItem(item.GameAssetId)), item =>
            Assert.Equal(definitions.ModSlots(item.GameAssetId).Count, TestGameData.Items.Traits.Of(definitions.UsableIndex(item.GameAssetId)).ModSlotCount));
    }

    // Drops the main weapon where the player stands.
    private static WorldPickup Drop(ScriptedPlayer session, RaidInventory inventory)
    {
        Assert.True(inventory.Apply(DropOf(inventory)));
        Assert.True(inventory.TryTakeDropped(out ContainerItem dropped));
        return session.Raid.Pickups.Drop(42, 1, dropped, new PickupRelease(session.Member.Spawn.Location, PlayerStartCapsule.Group.HalfHeight, 0), 0);
    }

    private static InventoryCommand DropOf(RaidInventory inventory) =>
        ShieldTests.Swap(inventory.Loadout, InventoryBlackboard.Firearm1Slot, inventory.Loadout, InventoryBlackboard.Firearm1Slot) with { Type = InventoryCommandType.DropItem };

    // The mods an extraction reports, in a report Host accepts.
    private static IReadOnlyList<CarriedMod> ModsIn(RaidInventory inventory)
    {
        IReadOnlyList<CarriedItem> home = inventory.CarriedHome(RaidOutcomes.Extracted);
        RaidResults.Validate(new RaidResult(Guid.NewGuid().ToString("D"), 42, 7, RaidOutcomes.Extracted, home));
        return [.. home.SelectMany(item => item.Mods)];
    }

    private static (string Weapon, string Mod) MainWeapon(RaidInventory inventory)
    {
        CarriedMod mod = Assert.Single(ModsIn(inventory));
        CarriedItem weapon = Assert.Single(inventory.CarriedHome(RaidOutcomes.Extracted), item => item.Place == CarriedPlaces.MainWeapon);
        Assert.Equal(mod.Item.InstanceId, Assert.Single(weapon.Mods).Item.InstanceId);
        return (weapon.Item.InstanceId, mod.Item.InstanceId);
    }

    // The loadout WeaponTests.WithWeapons builds, with a stat-changing mod installed in the first slot that accepts one.
    internal static (PlayerLoadout Loadout, string WeaponId, string ModId, long ModAsset, int ModSlot) ModdedLoadout()
    {
        PlayerLoadout loadout = WeaponTests.WithWeapons();
        LoadoutDefinitions definitions = TestGameData.Items.Definitions;
        InventoryItem weapon = loadout.Items.Single(item => item.GameAssetId == TestGameData.Items.FerroI.AssetId);
        StructuralItemSlots slots = (StructuralItemSlots)definitions.ByAsset[weapon.GameAssetId].SlotConfig!;
        for (int index = 0; index < slots.SlotAssetIds.Count; index++)
        {
            SingleItemSlot slot = (SingleItemSlot)definitions.ByAsset[slots.SlotAssetIds[index]].SlotConfig!;
            foreach (long asset in slot.AllowedSlotAssetIds)
            {
                ushort usable = checked((ushort)definitions.UsableIndex(asset));
                if (!TestGameData.Items.WeaponMods.TryGetValue(usable, out WeaponModDefinition? mod) || !ChangesStats(mod))
                {
                    continue;
                }

                string modId = Guid.NewGuid().ToString("D");
                InventoryItem modSlotNode = loadout.Items.Single(item => item.InstanceId == weapon.Slots[index]);
                InventoryItem installed = new(modId, asset, 1, [], 0.8, 1, "", "mod-test", 0);
                PlayerLoadout modded = loadout with
                {
                    Items = [.. loadout.Items.Select(item => item.InstanceId == modSlotNode.InstanceId ? item with { Slots = [modId] } : item), installed],
                };
                return (modded, weapon.InstanceId, modId, asset, index);
            }
        }

        throw new InvalidOperationException("The Ferro has no mod slot accepting a stat-changing mod");
    }

    private static bool ChangesStats(WeaponModDefinition mod) =>
        mod.Modifiers.Stats.ContainsKey(WeaponStat.ClipSize) || mod.Modifiers.Stats.ContainsKey(WeaponStat.FireRate) || mod.Modifiers.Stats.ContainsKey(WeaponStat.ReloadTime);

    private static (int Clip, double Rate, double Reload) Values(FirearmStats stats) => (stats.ClipSize, stats.FireRate, stats.ReloadSeconds);
}
