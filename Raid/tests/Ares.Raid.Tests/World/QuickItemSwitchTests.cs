using Ares.Common.Game.Inventory;
using Ares.Raid.World.Inventory;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>Switches away from a quick-use item in hand while the Ferro is the offhand.</summary>
public sealed class QuickItemSwitchTests
{
    private const ulong Ferro = 30;
    private const ulong Unarmed = 34;
    private const ulong First = 36;
    private const ulong Second = 37;
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);
    private const int FerroHandle = WeaponProtocol.FirstWeaponSlot;
    private const int NoItem = WeaponProtocol.NoItemHandle;

    // The first item is requested on this frame (the Ferro goes to the offhand), is idle in hand well before the control
    // is pressed, and the switch is requested with the control held.
    private const uint Drawn = 40;
    private const uint Pressed = 100;
    private const uint Switched = 120;
    private const uint Last = 200;

    [Fact]
    public void Another_quick_use_item_replaces_the_one_in_hand_without_drawing_the_offhand_ferro()
    {
        HealingItemDefinition recharger = HealingItemUseTests.Shield();
        HealingItemDefinition bandage = HealingItemUseTests.Bandage();
        (RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(recharger, bandage);
        Assert.Null(Run(weapons, objects, Second, 2));
        int from = Slot(weapons, Switched - 1, objects, recharger);
        int to = Slot(weapons, Last, objects, bandage);
        uint unequip = Ticks(Units(Times(recharger).UnequipSeconds));
        uint equip = Ticks(Units(Times(bandage).EquipSeconds));

        // The recharger is put away over its own put-away time, then the bandage is drawn over its draw time; the Ferro stays
        // the offhand throughout and never fires.
        List<(int, int, int, int, int, ulong, int)> expected = [];
        List<(int, int, int, int, int, ulong, int)> seen = [];
        for (uint frame = Switched; frame <= Last; frame++)
        {
            expected.Add(frame < Switched + unequip
                ? (from, to, from, FerroHandle, WeaponProtocol.EquipPhaseUnequipping, Units(Times(recharger).UnequipSeconds) - Elapsed(frame - Switched), FerroHandle)
                : frame < Switched + unequip + equip
                    ? (to, NoItem, from, FerroHandle, WeaponProtocol.EquipPhaseEquipping, Units(Times(bandage).EquipSeconds) - Elapsed(frame - Switched - unequip),
                        FerroHandle)
                    : (to, NoItem, from, FerroHandle, WeaponProtocol.EquipPhaseIdle, 0, FerroHandle));
            seen.Add(Fields(weapons, frame, objects));
        }

        Assert.Equal(expected, seen);
        Assert.Equal(0, weapons.ShotsFired);
        Assert.Null(weapons.Firearm);
    }

    [Fact]
    public void Another_stack_of_the_same_item_is_in_hand_at_once()
    {
        HealingItemDefinition bandage = HealingItemUseTests.Bandage();
        (RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(bandage, bandage);
        Assert.Null(Run(weapons, objects, Second, 2));
        int from = Slot(weapons, Switched - 1, objects, bandage);
        int to = Slot(weapons, Switched + 1, objects, bandage);

        // On the request frame the new stack is in hand and still the target, the old one the item put away; from the next
        // frame the new one is also the item put away and the old node is gone.
        Assert.NotEqual(from, to);
        Assert.Equal((to, to, from, FerroHandle, WeaponProtocol.EquipPhaseIdle, 0UL, FerroHandle), Fields(weapons, Switched, objects));
        Assert.Equal(2, Nodes(weapons, Switched, objects).Count);
        Assert.True(weapons.EquipTargetSet(Switched));
        Assert.All(Enumerable.Range((int)Switched + 1, (int)(Last - Switched)), frame =>
        {
            Assert.Equal((to, NoItem, to, FerroHandle, WeaponProtocol.EquipPhaseIdle, 0UL, FerroHandle), Fields(weapons, (uint)frame, objects));
            Assert.Single(Nodes(weapons, (uint)frame, objects));
            Assert.False(weapons.EquipTargetSet((uint)frame));
        });
        Assert.Equal(0, weapons.ShotsFired);
    }

    [Fact]
    public void The_offhand_ferro_is_drawn_back_over_its_offhand_draw_time_and_fires_only_once_idle()
    {
        HealingItemDefinition recharger = HealingItemUseTests.Shield();
        HealingItemDefinition bandage = HealingItemUseTests.Bandage();
        (RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(recharger, bandage);
        uint? shot = Run(weapons, objects, Ferro, 2);
        int from = Slot(weapons, Switched - 1, objects, recharger);
        uint unequip = Ticks(Units(Times(recharger).UnequipSeconds));
        uint equip = Ticks(Units(TestGameData.Items.FerroI.ReEquipFromItemSeconds));
        uint idle = Switched + unequip + equip;

        List<(int, int, int, int, int, ulong, int)> expected = [];
        List<(int, int, int, int, int, ulong, int)> seen = [];
        for (uint frame = Switched; frame <= Last; frame++)
        {
            expected.Add(frame < Switched + unequip
                ? (from, FerroHandle, from, FerroHandle, WeaponProtocol.EquipPhaseUnequipping, Units(Times(recharger).UnequipSeconds) - Elapsed(frame - Switched),
                    FerroHandle)
                : frame < idle
                    ? (FerroHandle, NoItem, from, NoItem, WeaponProtocol.EquipPhaseEquipping,
                        Units(TestGameData.Items.FerroI.ReEquipFromItemSeconds) - Elapsed(frame - Switched - unequip), FerroHandle)
                    : (FerroHandle, NoItem, from, NoItem, WeaponProtocol.EquipPhaseIdle, 0, FerroHandle));
            seen.Add(Fields(weapons, frame, objects));
        }

        Assert.Equal(expected, seen);
        Assert.True(shot is null || shot >= idle, $"A shot on frame {shot} before the Ferro is idle on frame {idle}");
    }

    [Fact]
    public void The_gun_behind_a_quick_use_item_keeps_its_cooldown()
    {
        HealingItemDefinition bandage = HealingItemUseTests.Bandage();
        (RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(bandage, bandage);
        weapons.Apply(new WeaponInput(30, 0, 0, 0), objects);
        weapons.Apply(new WeaponInput(31, Press, 0, 0), objects);
        ulong cooldown = FirearmRig.Read(weapons, WeaponProtocol.WeaponFireCooldownField, 31);

        uint frame = 32;
        for (; weapons.Firearm is not null; frame++)
        {
            Assert.True(frame < 31 + Ticks(cooldown));
            weapons.Apply(new WeaponInput(frame, 0, First, 1), objects);
        }

        Assert.Equal(cooldown - Elapsed(frame - 1 - 31), FirearmRig.Read(weapons, WeaponProtocol.WeaponFireCooldownField, frame - 1));
    }

    [Fact]
    public void Another_stack_takes_the_place_of_the_one_used_up_in_hand_at_once()
    {
        HealingItemDefinition bandage = HealingItemUseTests.Bandage();
        (RaidWeapons weapons, RaidInventory inventory, Dictionary<Guid, ulong> objects) = Carry(Asset(bandage), Asset(bandage));
        DrawFirst(weapons, objects);
        int from = Slot(weapons, Pressed - 1, objects, bandage);
        Assert.True(inventory.TakeFrom(inventory.Containers[inventory.Belt].Items[0]!.Id, 3));
        weapons.Apply(new WeaponInput(Pressed, Allowed, First, 1), objects);
        weapons.Apply(new WeaponInput(Pressed + 1, Allowed, First, 1), objects);

        int to = Slot(weapons, Pressed + 1, objects, bandage);
        Assert.NotEqual(from, to);
        Assert.Equal((to, to, from, FerroHandle, WeaponProtocol.EquipPhaseIdle, 0UL, FerroHandle), Fields(weapons, Pressed, objects));
        Assert.Equal((to, NoItem, to, FerroHandle, WeaponProtocol.EquipPhaseIdle, 0UL, FerroHandle), Fields(weapons, Pressed + 1, objects));
        Assert.Single(Nodes(weapons, Pressed + 1, objects));
    }

    /// <summary>
    /// A barricade takes both hands, which the client shows by itself: it hangs the gun on the raider's back. The inventory state
    /// names the gun as the offhand all the same, and the gun comes back once the last barricade is gone.
    /// </summary>
    [Fact]
    public void The_gun_stays_the_offhand_behind_a_barricade_and_comes_back_when_the_last_one_is_gone()
    {
        ItemDefinition barricade = TestGameData.Data.Items.ByTechnicalName[TestGameData.Data.Items.Barricades[0].TechnicalName];
        (RaidWeapons weapons, RaidInventory inventory, Dictionary<Guid, ulong> objects) = Carry(barricade.AssetId, Asset(HealingItemUseTests.Bandage()));
        DrawFirst(weapons, objects);
        uint drawn = Drawn + Ticks(Units(TestGameData.Items.FerroI.UnequipToItemsSeconds));
        int held = Fields(weapons, Pressed - 1, objects).Current;
        Assert.Equal((FerroHandle, held, FerroHandle, FerroHandle, WeaponProtocol.EquipPhaseUnequipping, Units(TestGameData.Items.FerroI.UnequipToItemsSeconds),
            FerroHandle), Fields(weapons, Drawn, objects));
        Assert.Equal((held, NoItem, FerroHandle, FerroHandle, WeaponProtocol.EquipPhaseEquipping, Units(barricade.EquipSeconds), FerroHandle), Fields(weapons, drawn, objects));
        Assert.Equal((held, NoItem, FerroHandle, FerroHandle, WeaponProtocol.EquipPhaseIdle, 0UL, FerroHandle), Fields(weapons, Pressed - 1, objects));

        Assert.True(inventory.TakeFrom(inventory.Containers[inventory.Belt].Items[0]!.Id, 3));
        for (uint frame = Pressed; frame <= Last; frame++)
        {
            weapons.Apply(new WeaponInput(frame, Allowed, First, 1), objects);
        }

        uint back = Pressed + 1 + Ticks(Units(barricade.UnequipSeconds));
        Assert.Equal((held, FerroHandle, FerroHandle, FerroHandle, WeaponProtocol.EquipPhaseIdle, 0UL, FerroHandle), Fields(weapons, Pressed, objects));
        Assert.Equal((held, FerroHandle, held, FerroHandle, WeaponProtocol.EquipPhaseUnequipping, Units(barricade.UnequipSeconds), FerroHandle),
            Fields(weapons, Pressed + 1, objects));
        Assert.Equal((FerroHandle, NoItem, held, NoItem, WeaponProtocol.EquipPhaseEquipping, Units(TestGameData.Items.FerroI.ReEquipFromItemSeconds), FerroHandle),
            Fields(weapons, back, objects));
        Assert.Equal((FerroHandle, NoItem, FerroHandle, NoItem, WeaponProtocol.EquipPhaseIdle, 0UL, FerroHandle), Fields(weapons, Last, objects));
    }

    [Theory]
    [InlineData(InventoryBlackboard.UnarmedSlot, WeaponProtocol.UnarmedHandle)]
    [InlineData(InventoryBlackboard.MeleeSlot, HandItemFields.RaiderToolHandle)]
    public void Without_a_gun_what_was_in_hand_before_the_last_barricade_comes_back(int slot, int handle)
    {
        const ulong Before = 32;
        ItemDefinition barricade = TestGameData.Data.Items.ByTechnicalName[TestGameData.Data.Items.Barricades[0].TechnicalName];
        RaidInventory inventory = new(TestGameData.Items, HealingItemUseTests.AddBeltItem(InventoryTests.StandardLoadout(), 0, barricade.AssetId, 1));
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Guid placed = inventory.Containers[inventory.Belt].Items[0]!.Id;
        Dictionary<Guid, ulong> objects = new()
        {
            [inventory.Containers[inventory.Loadout].Items[slot]!.Id] = Before,
            [placed] = First,
        };
        for (uint frame = 30; frame <= Last + 60; frame++)
        {
            if (frame == Last)
            {
                Assert.True(inventory.TakeFrom(placed, 1));
            }

            // The client asks for nothing once the barricade is gone.
            weapons.Apply(frame < Drawn ? new WeaponInput(frame, Allowed, 0, 0)
                : frame < Pressed ? new WeaponInput(frame, Allowed, Before, 1)
                : new WeaponInput(frame, Allowed, First, 2), objects);
        }

        int held = Fields(weapons, Last - 1, objects).Current;
        Assert.Equal((held, NoItem, handle, handle, WeaponProtocol.EquipPhaseIdle, 0UL, handle), Fields(weapons, Last - 1, objects));
        Assert.Equal((handle, NoItem, handle, NoItem, WeaponProtocol.EquipPhaseIdle, 0UL, handle), Fields(weapons, Last + 60, objects));
        Assert.Empty(Nodes(weapons, Last + 60, objects));
        Assert.Null(weapons.Firearm);
    }

    private static (RaidWeapons Weapons, Dictionary<Guid, ulong> Objects) Prepare(HealingItemDefinition first, HealingItemDefinition second)
    {
        (RaidWeapons weapons, _, Dictionary<Guid, ulong> objects) = Carry(Asset(first), Asset(second));
        return (weapons, objects);
    }

    // The Ferro is carried, with three of each item in the belt.
    private static (RaidWeapons Weapons, RaidInventory Inventory, Dictionary<Guid, ulong> Objects) Carry(long first, long second)
    {
        RaidInventory inventory = new(TestGameData.Items,
            HealingItemUseTests.AddBeltItem(HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, first, 3), 1, second, 3));
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        ContainerItem?[] belt = [.. inventory.Containers[inventory.Belt].Items];
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = Ferro,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = Unarmed,
            [belt[0]!.Id] = First,
            [belt[1]!.Id] = Second,
        };
        return (new RaidWeapons(inventory, TestGameData.Data), inventory, objects);
    }

    // The Ferro is put away for the first item, which is idle in hand on the last frame.
    private static void DrawFirst(RaidWeapons weapons, Dictionary<Guid, ulong> objects)
    {
        for (uint frame = 30; frame < Pressed; frame++)
        {
            weapons.Apply(new WeaponInput(frame, Allowed, frame < Drawn ? 0 : First, frame < Drawn ? (byte)0 : (byte)1), objects);
        }
    }

    /// <summary>
    /// The Ferro is in hand, the first item is drawn, the control is pressed and held, and the switch is requested with it
    /// held. A shot goes off only on a frame with the Ferro idle in hand; returns the first one after the Ferro was put
    /// away, if any.
    /// </summary>
    private static uint? Run(RaidWeapons weapons, Dictionary<Guid, ulong> objects, ulong target, byte change)
    {
        uint? shot = null;
        for (uint frame = 30; frame <= Last; frame++)
        {
            ulong flags = frame < Pressed ? Allowed : frame == Pressed ? Press : Hold;
            (ulong wanted, byte count) = frame < Drawn ? (0UL, (byte)0) : frame < Switched ? (First, (byte)1) : (target, change);
            int shots = weapons.ShotsFired;
            weapons.Apply(new WeaponInput(frame, flags, wanted, count), objects);
            if (weapons.ShotsFired == shots)
            {
                continue;
            }

            (int current, _, _, _, int phase, _, _) = Fields(weapons, frame, objects);
            Assert.Equal((FerroHandle, WeaponProtocol.EquipPhaseIdle), (current, phase));
            shot ??= frame >= Drawn ? frame : null;
        }

        return shot;
    }

    private static (int Current, int Target, int PutAway, int Offhand, int Phase, ulong Timer, int LastWanted) Fields(RaidWeapons weapons, uint frame,
        Dictionary<Guid, ulong> objects)
    {
        PendulumVariable node = weapons.Variables(frame, objects).Single(variable => variable.Slot == WeaponProtocol.InventorySlot);
        return ((int)Field(node, WeaponProtocol.InventoryCurrentField), (int)Field(node, WeaponProtocol.InventoryTargetField),
            (int)Field(node, WeaponProtocol.InventoryUnequipFromField), (int)Field(node, WeaponProtocol.InventoryOffhandField),
            (int)Field(node, WeaponProtocol.InventoryEquipPhaseField), Field(node, WeaponProtocol.InventoryEquipTimerField) ^ 0x80000000U,
            (int)Field(node, WeaponProtocol.InventoryLastWantedField));
    }

    private static List<PendulumVariable> Nodes(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects) =>
        [.. weapons.Variables(frame, objects).Where(variable => variable.DescriptorId == QuickItemNodes.PlainItemNodeDescriptor)];

    // The slot of the newest node of the item at the frame.
    private static int Slot(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects, HealingItemDefinition item) =>
        Nodes(weapons, frame, objects).Last(node => Field(node, QuickItemNodes.PlainItemNodeAssetField) == Index(item)).Slot;

    private static ulong Field(PendulumVariable node, int field) =>
        PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], PendulumCodec.Default.Value(node.DescriptorId, node.Values));

    private static long Asset(HealingItemDefinition item) => TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].AssetId;

    private static ulong Index(HealingItemDefinition item) => checked((ulong)TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].UsableIndex);

    private static QuickUseTimes Times(HealingItemDefinition item) => TestGameData.Items.Traits.Of(checked((int)Index(item))).QuickUse!;

    private static ulong Units(double seconds) => (ulong)Math.Round(seconds * PawnBlackboard.TimePerTick / PawnBlackboard.TickSeconds);

    private static uint Ticks(ulong units) => Math.Max(1, (uint)((units + PawnBlackboard.TimePerTick - 1) / PawnBlackboard.TimePerTick));

    private static ulong Elapsed(uint frames) => frames * PawnBlackboard.TimePerTick;
}
