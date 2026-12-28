using Ares.Common.Game.Inventory;
using Ares.Raid.World.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;
using static Ares.Raid.Tests.World.FirearmRig;

namespace Ares.Raid.Tests.World;

/// <summary>Weapon mods fitted, exchanged and taken off during a raid.</summary>
public sealed class ModFittingTests
{
    private const string Bettina = "DA_Item_AssaultRifle_Heavy_01";
    private const string Pistol = "DA_Item_Pistol_01";
    private const string Compensator1 = "DA_Item_WeaponMod_Muzzle_Compensator_01";
    private const string Compensator3 = "DA_Item_WeaponMod_Muzzle_Compensator_03";
    private const string VerticalGrip2 = "DA_Item_WeaponMod_UnderBarrel_VerticalGrip_02";
    private const string LightMagazine1 = "DA_Item_WeaponMod_MagazineLight_Extended_01";
    private const string LightMagazine3 = "DA_Item_WeaponMod_MagazineLight_Extended_03";

    // The Bettina's mod slots.
    private const int Muzzle = 0;
    private const int UnderBarrel = 1;

    // The Pistol's magazine slot, and the rounds its magazine holds with and without the first extended one.
    private const int Magazine = 1;
    private const int PlainClip = 12;
    private const int ExtendedClip = 17;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mod_from_the_backpack_or_an_open_container_changes_the_gun_in_hand_at_once(bool fromContainer)
    {
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(Bettina, 60);
        FirearmStats plain = Stats(inventory, gun);
        ContainerItem grip = New(VerticalGrip2);
        double weight = inventory.Weight;
        (int from, int slot) = fromContainer
            ? (inventory.OpenWorldContainer([grip], TestGameData.Items.UnitWeights), 0)
            : (inventory.Backpack, Carry(inventory, grip));

        Assert.True(inventory.Apply(ShieldTests.Swap(from, slot, ModsOf(gun), UnderBarrel)));
        weapons.Apply(new WeaponInput(Drawn + 1, 0, 0, 0));

        Assert.Equal(grip.Id, inventory.Containers[ModsOf(gun)].Items[UnderBarrel]!.Id);
        Assert.Null(inventory.Containers[from].Items[slot]);
        Assert.Equal(weight + TestGameData.Items.UnitWeights[grip.AssetIndex], inventory.Weight, precision: 9);
        Assert.NotEqual(plain, Stats(inventory, gun));
        Assert.Equal(1UL, Read(weapons, FirearmProtocol.ModStatesVersionField, Drawn + 1));
        Assert.Equal([255UL, TestGameData.Items.ModPositions[grip.AssetIndex], 255UL], ModStates(weapons, Drawn + 1));

        CarriedMod home = Assert.Single(MainWeapon(inventory, RaidOutcomes.Extracted).Mods);
        Assert.Equal((UnderBarrel, grip.Id.ToString("D")), (home.Slot, home.Item.InstanceId));
    }

    [Fact]
    public void A_mod_slot_takes_only_its_own_kind_of_mod()
    {
        (RaidInventory inventory, _, ContainerItem gun) = Armed(Bettina, 60);
        int grip = Carry(inventory, New(VerticalGrip2));
        int magazine = Carry(inventory, New(LightMagazine1));
        int rounds = Slot(inventory, Ammo(gun));
        ContainerItem?[] before = Everything(inventory);

        foreach ((int from, int to) in ((int, int)[])[(grip, Muzzle), (magazine, Muzzle), (magazine, UnderBarrel), (rounds, UnderBarrel), (grip, 3)])
        {
            Assert.False(inventory.Apply(ShieldTests.Swap(inventory.Backpack, from, ModsOf(gun), to)));
            Assert.Equal(before, Everything(inventory));
        }
    }

    /// <summary>Host refuses all a raider brings home when one mod is in a slot that is not for it.</summary>
    [Fact]
    public void The_mods_a_slot_takes_are_those_Host_accepts_in_it()
    {
        LoadoutDefinitions definitions = TestGameData.Items.Definitions;
        Assert.All(TestGameData.Items.Firearms, gun =>
        {
            long[] assets = [TestGameData.Items.AssetIds[gun.Key], .. TestGameData.Items.Carried[gun.Key].QualityAssetIds];
            Assert.All(assets, asset => Assert.Equal(gun.Value.ModSlots, (definitions.ByAsset[asset].SlotConfig as StructuralItemSlots)?.SlotAssetIds ?? []));
        });
        Assert.All(TestGameData.Items.Firearms.Values.SelectMany(gun => gun.ModSlots).Distinct(), slot => Assert.Equal(
            TestGameData.Items.WeaponMods.Where(mod => mod.Value.ModSlot == slot).Select(mod => (int)mod.Key).Order(),
            ((SingleItemSlot)definitions.ByAsset[slot].SlotConfig!).AllowedSlotAssetIds.Select(definitions.UsableIndex).Order()));
    }

    [Fact]
    public void A_mod_changes_places_with_the_installed_one()
    {
        (RaidInventory inventory, _, ContainerItem gun) = Armed(Bettina, 60, 0, Compensator1);
        ContainerItem installed = inventory.Containers[ModsOf(gun)].Items[Muzzle]!;
        ContainerItem better = New(Compensator3);
        int slot = Carry(inventory, better);
        double weight = inventory.Weight;

        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Backpack, slot, ModsOf(gun), Muzzle)));

        Assert.Equal((better, installed), (inventory.Containers[ModsOf(gun)].Items[Muzzle], inventory.Containers[inventory.Backpack].Items[slot]));
        Assert.Equal(weight, inventory.Weight, precision: 9);

        // The other way round, and not with something that is no mod of the slot.
        Assert.True(inventory.Apply(ShieldTests.Swap(ModsOf(gun), Muzzle, inventory.Backpack, slot)));
        Assert.Equal(installed, inventory.Containers[ModsOf(gun)].Items[Muzzle]);
        Assert.False(inventory.Apply(ShieldTests.Swap(ModsOf(gun), Muzzle, inventory.Backpack, Slot(inventory, Ammo(gun)))));
        Assert.Equal(installed, inventory.Containers[ModsOf(gun)].Items[Muzzle]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mod_moves_to_another_gun_in_hand_or_in_the_backpack(bool inBackpack)
    {
        (RaidInventory inventory, _, ContainerItem gun) = Armed(Bettina, 60, 0, Compensator1);
        ContainerItem mod = inventory.Containers[ModsOf(gun)].Items[Muzzle]!;
        ContainerItem other = PickUpGun(inventory, Bettina);
        if (inBackpack)
        {
            int free = inventory.Containers[inventory.Backpack].Items.ToList().FindIndex(item => item is null);
            Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Loadout, InventoryBlackboard.Firearm2Slot, inventory.Backpack, free)));
        }

        Assert.True(inventory.Apply(ShieldTests.Swap(ModsOf(gun), Muzzle, ModsOf(other), Muzzle)));

        Assert.Null(inventory.Containers[ModsOf(gun)].Items[Muzzle]);
        Assert.Equal(mod, inventory.Containers[ModsOf(other)].Items[Muzzle]);
        CarriedItem home = Assert.Single(Home(inventory, RaidOutcomes.Extracted), item => item.Mods.Count > 0);
        Assert.Equal((other.Id.ToString("D"), mod.Id.ToString("D")), (home.Item.InstanceId, home.Mods[0].Item.InstanceId));
    }

    [Fact]
    public void A_mod_taken_off_with_a_full_backpack_can_only_be_dropped()
    {
        (RaidInventory inventory, _, ContainerItem gun) = Armed(Bettina, 60, 0, Compensator1);
        ContainerItem mod = inventory.Containers[ModsOf(gun)].Items[Muzzle]!;
        Fill(inventory, Ammo(gun));

        Assert.All(Enumerable.Range(0, inventory.Containers[inventory.Backpack].Items.Count),
            slot => Assert.False(inventory.Apply(ShieldTests.Swap(ModsOf(gun), Muzzle, inventory.Backpack, slot))));
        Assert.Equal(mod, inventory.Containers[ModsOf(gun)].Items[Muzzle]);

        Assert.True(inventory.Apply(InventoryTests.Drop(ModsOf(gun), Muzzle)));
        Assert.True(inventory.TryTakeDropped(out ContainerItem dropped));
        Assert.Equal(mod, dropped);
        Assert.Null(inventory.Containers[ModsOf(gun)].Items[Muzzle]);
    }

    [Fact]
    public void Rounds_a_smaller_magazine_does_not_hold_go_back_to_the_carried_ones()
    {
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(Pistol, 60, 0, LightMagazine1);
        Assert.Equal(ExtendedClip, Loaded(inventory, gun).AmmoInClip);
        int carried = inventory.Rounds(Ammo(gun));
        double weight = inventory.Weight;
        int free = inventory.Containers[inventory.Backpack].Items.ToList().FindIndex(item => item is null);
        uint version = inventory.Version;

        Assert.True(inventory.Apply(ShieldTests.Swap(ModsOf(gun), Magazine, inventory.Backpack, free)));
        weapons.Apply(new WeaponInput(Drawn + 1, 0, 0, 0));

        Assert.Equal((PlainClip, carried + ExtendedClip - PlainClip), (Loaded(inventory, gun).AmmoInClip, inventory.Rounds(Ammo(gun))));
        Assert.Equal((ulong)PlainClip, Read(weapons, WeaponProtocol.WeaponAmmoField, Drawn + 1));
        Assert.Equal((ulong)PlainClip, Read(weapons, WeaponProtocol.WeaponClipSizeField, Drawn + 1));
        Assert.Equal(weight, inventory.Weight, precision: 9);
        Assert.Equal(version + 1, inventory.Version);
        Assert.False(inventory.TryTakeDropped(out _));

        // A larger magazine comes with no rounds, and an exchange for a smaller one gives up what it does not hold.
        int large = Carry(inventory, New(LightMagazine3));
        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Backpack, large, ModsOf(gun), Magazine)));
        Assert.Equal(PlainClip, Loaded(inventory, gun).AmmoInClip);
        Assert.True(inventory.SetChamber(gun.Id, Stats(inventory, gun).ClipSize, consumeReserve: true));
        int all = inventory.Rounds(Ammo(gun)) + Loaded(inventory, gun).AmmoInClip;
        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Backpack, free, ModsOf(gun), Magazine)));
        Assert.Equal((ExtendedClip, all - ExtendedClip), (Loaded(inventory, gun).AmmoInClip, inventory.Rounds(Ammo(gun))));
    }

    [Fact]
    public void Rounds_without_room_fall_to_the_ground_with_the_move_that_took_the_magazine_off()
    {
        ScriptedPlayer session = new(loadout: Loadout(Pistol, 60, 0, LightMagazine1));
        session.Possess();
        RaidInventory inventory = session.Member.Inventory;
        ContainerItem gun = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
        Fill(inventory, Ammo(gun));
        Assert.True(inventory.Apply(InventoryTests.Drop(inventory.Backpack, 0)));
        Assert.True(inventory.TryTakeDropped(out _));
        int carried = inventory.Rounds(Ammo(gun));
        (uint start, _) = session.Settle(30, 100);

        session.Input(start, start + 1, position: session.Member.Spawn.Location, inventory: ShieldTests.Swap(ModsOf(gun), Magazine, inventory.Backpack, 0));

        Assert.Equal((1, 0), (session.Channels.InventoryMoves, session.Channels.RejectedInventoryRequests));
        Assert.Equal((PlainClip, carried), (Loaded(inventory, gun).AmmoInClip, inventory.Rounds(Ammo(gun))));
        ContainerItem dropped = Assert.Single(session.Raid.Pickups.All, pickup => pickup.Item.AssetIndex == Ammo(gun)).Item;
        Assert.Equal(ExtendedClip - PlainClip, dropped.Amount);
    }

    [Fact]
    public void A_gun_in_an_open_container_keeps_its_mods_until_it_is_taken()
    {
        (RaidInventory inventory, _, _) = Armed(Bettina, 60);
        int grip = Carry(inventory, New(VerticalGrip2));
        ContainerItem mod = New(Compensator1);
        int loot = inventory.OpenWorldContainer([New(Bettina) with { Mods = [mod, null, null] }, null], TestGameData.Items.UnitWeights);
        ContainerItem found = inventory.LootItems[0]!;
        int free = inventory.Containers[inventory.Backpack].Items.ToList().FindIndex(item => item is null);

        Assert.False(inventory.Apply(ShieldTests.Swap(inventory.Backpack, grip, ModsOf(found), UnderBarrel)));
        Assert.False(inventory.Apply(ShieldTests.Swap(ModsOf(found), Muzzle, inventory.Backpack, free)));

        Assert.True(inventory.Apply(ShieldTests.Swap(loot, 0, inventory.Loadout, InventoryBlackboard.Firearm2Slot)));
        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Backpack, grip, ModsOf(found), UnderBarrel)));
        Assert.True(inventory.Apply(ShieldTests.Swap(ModsOf(found), Muzzle, loot, 1)));
        Assert.Equal([null, mod.Id], inventory.CloseWorldContainer().Select(item => item?.Id));
    }

    [Fact]
    public void A_container_that_only_gives_takes_no_mod_in_exchange()
    {
        (RaidInventory inventory, _, ContainerItem gun) = Armed(Bettina, 60, 0, Compensator1);
        ContainerItem?[] mods = [.. inventory.Containers[ModsOf(gun)].Items];
        int loot = inventory.OpenWorldContainer([New(Compensator3), New(VerticalGrip2)], TestGameData.Items.UnitWeights, takeOnly: true);

        Assert.False(inventory.Apply(ShieldTests.Swap(loot, 0, ModsOf(gun), Muzzle)));
        Assert.Equal(mods, inventory.Containers[ModsOf(gun)].Items);
        Assert.True(inventory.Apply(ShieldTests.Swap(loot, 1, ModsOf(gun), UnderBarrel)));
    }

    [Fact]
    public void A_mod_fitted_in_the_raid_stays_on_a_dropped_gun_and_lies_on_the_body_of_its_dead_owner()
    {
        (RaidInventory inventory, _, ContainerItem gun) = Armed(Bettina, 60);
        ContainerItem grip = New(VerticalGrip2);
        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Backpack, Carry(inventory, grip), ModsOf(gun), UnderBarrel)));

        IReadOnlyList<ContainerItem> body = inventory.DeathDrops(TestGameData.Data.PlayerDowned, TestGameData.Data.Items, keepSafePocket: true);
        ContainerItem bodyGun = Assert.Single(body, item => item.Id == gun.Id);
        Assert.Equal([null, grip.Id, null], bodyGun.Mods!.Select(mod => mod?.Id));
        Assert.DoesNotContain(body, item => item.Id == grip.Id);

        Assert.True(inventory.Apply(InventoryTests.Drop(inventory.Loadout, InventoryBlackboard.Firearm1Slot)));
        Assert.True(inventory.TryTakeDropped(out ContainerItem dropped));
        Assert.Equal([null, grip.Id, null], dropped.Mods!.Select(mod => mod?.Id));

        // Nobody's mod slots any more: the gun's old mod container takes nothing.
        int spare = Carry(inventory, New(VerticalGrip2));
        Assert.False(inventory.Apply(ShieldTests.Swap(inventory.Backpack, spare, ModsOf(gun), UnderBarrel)));

        RaidInventory finder = new(TestGameData.Items, InventoryTests.StandardLoadout());
        Assert.Equal(1, finder.PickUp(dropped));
        Assert.Equal(grip.Id.ToString("D"), Assert.Single(MainWeapon(finder, RaidOutcomes.Extracted).Mods).Item.InstanceId);
    }

    [Fact]
    public void A_returned_loadout_holds_a_brought_mod_that_was_on_a_found_gun()
    {
        (RaidInventory inventory, _, ContainerItem gun) = Armed(Bettina, 60, 0, Compensator1);
        ContainerItem mod = inventory.Containers[ModsOf(gun)].Items[Muzzle]!;
        ContainerItem found = PickUpGun(inventory, Bettina);
        Assert.True(inventory.Apply(ShieldTests.Swap(ModsOf(gun), Muzzle, ModsOf(found), Muzzle)));
        int grip = Carry(inventory, New(VerticalGrip2));
        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Backpack, grip, ModsOf(gun), UnderBarrel)));

        IReadOnlyList<CarriedItem> home = Home(inventory, RaidOutcomes.Returned);

        // Neither the found gun nor the found grip on the brought one.
        Assert.DoesNotContain(home, item => item.Item.InstanceId == found.Id.ToString("D"));
        Assert.All(home, item => Assert.Empty(item.Mods));
        Assert.Equal(CarriedPlaces.Backpack, Assert.Single(home, item => item.Item.InstanceId == mod.Id.ToString("D")).Place);
    }

    private static int ModsOf(ContainerItem gun) => gun.ModContainerId!.Value;

    private static ContainerItem New(string name) =>
        new(checked((ushort)TestGameData.Data.Items.ByTechnicalName[name].UsableIndex), Guid.NewGuid(), 1, 1);

    // Picks an item up; returns the backpack slot it went into.
    private static int Carry(RaidInventory inventory, ContainerItem item)
    {
        Assert.Equal(1, inventory.PickUp(item));
        return inventory.Containers[inventory.Backpack].Items.ToList().FindIndex(held => held?.Id == item.Id);
    }

    // Picks up a gun into the second weapon slot.
    private static ContainerItem PickUpGun(RaidInventory inventory, string name)
    {
        ContainerItem gun = New(name);
        Assert.Equal(1, inventory.PickUp(gun));
        ContainerItem held = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm2Slot]!;
        Assert.Equal(gun.Id, held.Id);
        return held;
    }

    private static int Slot(RaidInventory inventory, ushort asset) =>
        inventory.Containers[inventory.Backpack].Items.ToList().FindIndex(item => item?.AssetIndex == asset);

    // Fills every slot that takes rounds, and every stack of them.
    private static void Fill(RaidInventory inventory, ushort ammo)
    {
        int stack = TestGameData.Items.MaxAmount(ammo);
        int stacks = 0;
        while (inventory.PickUp(new ContainerItem(ammo, Guid.NewGuid(), stack, 1)) > 0)
        {
            Assert.True(++stacks < 100);
        }

        Assert.All(inventory.Containers[inventory.Backpack].Items, Assert.NotNull);
    }

    private static ContainerItem?[] Everything(RaidInventory inventory) => [.. inventory.Containers.SelectMany(container => container.Items)];

    // What comes home, in a report Host accepts.
    private static IReadOnlyList<CarriedItem> Home(RaidInventory inventory, string outcome)
    {
        IReadOnlyList<CarriedItem> home = inventory.CarriedHome(outcome);
        RaidResults.Validate(new RaidResult(Guid.NewGuid().ToString("D"), 42, 7, outcome, home));
        return home;
    }

    private static CarriedItem MainWeapon(RaidInventory inventory, string outcome) =>
        Assert.Single(Home(inventory, outcome), item => item.Place == CarriedPlaces.MainWeapon);
}
