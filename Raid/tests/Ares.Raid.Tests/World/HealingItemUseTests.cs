using Ares.Common.Game.Inventory;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class HealingItemUseTests
{
    private const ulong Ferro = 30;
    private const ulong Unarmed = 34;
    private const ulong Healing = 36;
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);

    // The item is drawn by this frame (the Ferro goes to the offhand from frame 40, then the item is drawn); the use starts on it.
    private const uint Start = 80;

    [Fact]
    public void Every_healing_item_is_held_and_drawn_from_the_belt_with_its_own_times()
    {
        Assert.NotEmpty(TestGameData.Data.Items.HealingItems);
        foreach (HealingItemDefinition item in TestGameData.Data.Items.HealingItems)
        {
            ItemDefinition definition = TestGameData.Data.Items.ByTechnicalName[item.TechnicalName];
            ItemTraits traits = TestGameData.Items.Traits.Of(definition.UsableIndex);
            Assert.Equal(item, traits.Healing);
            Assert.Equal(item.ItemClass, traits.HeldClass);
            Assert.Equal(new QuickUseTimes(definition.UnequipSeconds, definition.EquipSeconds), traits.QuickUse);
            Assert.Equal(item.ItemClass, TestGameData.Items.HeldItemClasses[checked((ushort)definition.UsableIndex)]);
        }
    }

    [Fact]
    public void A_held_use_completes_after_its_hold_time_takes_one_from_the_stack_and_shows_it_on_the_node_a_frame_later()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects, HealingItemDefinition item, Guid id) = Prepare(Bandage, 3);
        uint completion = Start + Frames(item.HoldDuration);
        Draw(weapons, objects);
        weapons.Apply(new WeaponInput(Start, Press, Healing, 1), objects);

        Assert.Equal(new ItemUseState(id, true, null), weapons.UseState);
        Assert.True(weapons.HeldItem.BeingUsed);
        // The item makes its user walk while the use runs.
        HeldItemInput held = weapons.HeldItem with { FireDown = true, AllowPrimary = true };
        Assert.True(HeldItemMovement.Step(default, held, 0, PawnBlackboard.TickSeconds).ForceWalk);
        Assert.False(HeldItemMovement.AllowsSprint(HeldItemMovement.Step(default, held, 0, PawnBlackboard.TickSeconds), null, true));
        PendulumVariable node = Node(weapons, Start, objects);
        Assert.Equal((QuickItemNodes.PlainItemNodeDescriptor, QuickItemNodes.PlainItemNodePages), (node.DescriptorId, node.Size));
        Assert.Equal(0x8000001AUL, Field(node, QuickItemNodes.PlainItemNodeDataField));
        Assert.Equal(Index(item), Field(node, QuickItemNodes.PlainItemNodeAssetField));
        Assert.Equal((ulong)WeaponProtocol.DurabilityMaximum, Field(node, QuickItemNodes.PlainItemNodeDurabilityField));
        Assert.Equal(Healing, Field(node, QuickItemNodes.PlainItemNodeItemInstanceField));
        Assert.Equal(Signed(3), Field(node, QuickItemNodes.PlainItemNodeCountField));
        Assert.Equal(1UL, Field(node, QuickItemNodes.PlainItemNodeUseBitsField));
        Assert.Equal((ulong)LastItemUseState.PrimaryUse, Field(node, QuickItemNodes.PlainItemNodeLastUseStateField));
        Assert.Equal(Time(Start), Field(node, QuickItemNodes.PlainItemNodeUseStartTimeField));

        Run(weapons, objects, Start + 1, completion - 1, Hold);
        Assert.Empty(weapons.TakeCompletedUses());
        Assert.Equal(3, Belt(inventory, id)!.Amount);
        Run(weapons, objects, completion, completion, Hold);

        // The hold timer ends the use and takes the item: the item object shows it at once, the node still shows the use on
        // the full stack.
        Assert.Equal([new CompletedUse(item, id, completion)], weapons.TakeCompletedUses());
        Assert.Empty(weapons.TakeCompletedUses());
        Assert.Equal(new ItemUseState(id, false, ItemEndUseReason.Finished), weapons.UseState);
        Assert.Equal(2, Belt(inventory, id)!.Amount);
        Assert.True(weapons.HeldItem.BeingUsed);
        PendulumVariable ending = Node(weapons, completion, objects);
        Assert.Equal((1UL, Signed(3)), (Field(ending, QuickItemNodes.PlainItemNodeUseBitsField), Field(ending, QuickItemNodes.PlainItemNodeCountField)));

        // The next frame shows the end and the smaller stack on the node.
        Run(weapons, objects, completion + 1, completion + 1, Hold);
        Assert.Equal(2, Belt(inventory, id)!.Amount);
        PendulumVariable after = Node(weapons, completion + 1, objects);
        Assert.Equal(0UL, Field(after, QuickItemNodes.PlainItemNodeUseBitsField));
        Assert.Equal(Signed(2), Field(after, QuickItemNodes.PlainItemNodeCountField));
        Assert.Equal((ulong)ItemEndUseReason.Finished, Field(after, QuickItemNodes.PlainItemNodeLastEndUseReasonField));
        // The end time keeps its default, and the completion frame keeps the full stack.
        Assert.Equal(Signed(-1), Field(after, QuickItemNodes.PlainItemNodeLastUseTimeField));
        Assert.Equal(Signed(3), Field(Node(weapons, completion, objects), QuickItemNodes.PlainItemNodeCountField));
        Assert.False(weapons.HeldItem.BeingUsed);
        Assert.Empty(weapons.TakeCompletedUses());
    }

    [Fact]
    public void A_use_on_another_raider_completes_and_shows_like_ones_own_and_keeps_that_from_starting_meanwhile()
    {
        const ulong Raider = 77;
        const ulong OnOther = Allowed | (1UL << FirearmProtocol.AllowSecondaryBit) | (1UL << WeaponProtocol.SecondaryDownBit);
        const ulong Holding = OnOther | (1UL << WeaponProtocol.SecondaryOldBit);
        const ulong SecondaryRuns = 1UL << QuickItemNodes.SecondaryBeingUsedBit;
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects, HealingItemDefinition item, Guid id) = Prepare(Bandage, 3);
        weapons.OtherVitals = (_, character) => character == Raider ? new RaiderVitals(50, 100, false, 0, 0, false, false) : null;
        uint completion = Start + Frames(item.HoldDuration);
        Draw(weapons, objects);
        for (uint frame = Start; frame <= completion; frame++)
        {
            ulong flags = frame == Start ? OnOther : Holding | (frame == Start + 2 ? Press : 0);
            weapons.Apply(new WeaponInput(frame, flags, Healing, 1) { ItemUseTarget = Raider }, objects);
            Assert.False(weapons.UseState!.Value.BeingUsed);
            Assert.Equal(frame < completion, weapons.UseState.Value.SecondaryBeingUsed);
        }

        Assert.Equal([new CompletedUse(item, id, completion) { Target = Raider }], weapons.TakeCompletedUses());
        Assert.Equal(2, Belt(inventory, id)!.Amount);
        PendulumVariable ending = Node(weapons, completion, objects);
        Assert.Equal((SecondaryRuns, Signed(3)), (Field(ending, QuickItemNodes.PlainItemNodeUseBitsField), Field(ending, QuickItemNodes.PlainItemNodeCountField)));

        Run(weapons, objects, completion + 1, completion + 1, Holding);
        PendulumVariable after = Node(weapons, completion + 1, objects);
        Assert.Equal((0UL, Signed(2)), (Field(after, QuickItemNodes.PlainItemNodeUseBitsField), Field(after, QuickItemNodes.PlainItemNodeCountField)));
        Assert.Equal((ulong)LastItemUseState.SecondaryUse, Field(after, QuickItemNodes.PlainItemNodeLastUseStateField));
        Assert.Equal((ulong)ItemEndUseReason.Finished, Field(after, QuickItemNodes.PlainItemNodeLastEndUseReasonField));
    }

    [Fact]
    public void The_item_node_shows_the_stack_from_its_first_frame()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects, _, _) = Prepare(Bandage, 3);
        Draw(weapons, objects);
        uint drawn = Enumerable.Range(40, (int)(Start - 40)).Select(frame => (uint)frame)
            .First(frame => InventoryField(weapons, frame, objects, WeaponProtocol.InventoryEquipPhaseField) == WeaponProtocol.EquipPhaseIdle);

        Assert.True(drawn > 40);
        Assert.Equal(Signed(3), Field(Node(weapons, 40, objects), QuickItemNodes.PlainItemNodeCountField));
        Assert.Equal(Signed(3), Field(Node(weapons, drawn + 1, objects), QuickItemNodes.PlainItemNodeCountField));
    }

    [Fact]
    public void A_press_while_the_item_is_drawn_is_buffered_and_starts_the_use_once_the_drawn_item_updates()
    {
        uint drawn = DrawnFrame();
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects, _, Guid id) = Prepare(Bandage, 3);
        uint press = drawn - 3;
        Run(weapons, objects, 30, 39, Allowed, 0, 0);
        Run(weapons, objects, 40, press - 1, Allowed);
        weapons.Apply(new WeaponInput(press, Press, Healing, 1), objects);

        Assert.True(weapons.HeldItem.PrimaryUseBuffered);
        // While the press waits it blocks sprinting as a use does.
        Assert.Equal(42, HeldItemMovement.Step(default, weapons.HeldItem, 0, PawnBlackboard.TickSeconds).UseSprintBlockTimer);
        // The frame the draw ends on does not run the item yet.
        Run(weapons, objects, press + 1, drawn, Hold);
        Assert.Null(weapons.UseState);
        Run(weapons, objects, drawn + 1, drawn + 3, Hold);

        Assert.Equal(new ItemUseState(id, true, null), weapons.UseState);
        Assert.False(weapons.HeldItem.PrimaryUseBuffered);
        Assert.Equal(Time(drawn + 1), Field(Node(weapons, drawn + 3, objects), QuickItemNodes.PlainItemNodeUseStartTimeField));
        for (uint frame = press; frame <= drawn + 3; frame++)
        {
            // The flag shows the buffer until the use takes it; its start follows the end time of each held frame until then.
            Assert.Equal(frame <= drawn, (InventoryField(weapons, frame, objects, InventoryStateFields.FlagsField) & InventoryStateFields.BufferedPrimaryFireFlag) != 0);
            Assert.Equal(Time(Math.Min(frame, drawn + 1) + 1), InventoryField(weapons, frame, objects, InventoryStateFields.BufferedFireStartTickField));
        }
    }

    [Fact]
    public void A_released_press_waits_for_the_item_until_its_buffer_time_runs_out()
    {
        uint drawn = DrawnFrame();
        uint press = drawn - 3;
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects, HealingItemDefinition item, Guid id) = Prepare(Bandage, 3);
        Run(weapons, objects, 30, 39, Allowed, 0, 0);
        Run(weapons, objects, 40, press - 1, Allowed);
        weapons.Apply(new WeaponInput(press, Press, Healing, 1), objects);
        Run(weapons, objects, press + 1, drawn + 1 + Frames(item.HoldDuration), Allowed);

        // A press released during the draw starts the use, which then runs to its end without the control.
        Assert.Equal(new ItemUseState(id, false, ItemEndUseReason.Finished), weapons.UseState);
        Assert.Single(weapons.TakeCompletedUses());

        (_, weapons, objects, _, _) = Prepare(Bandage, 3);
        Run(weapons, objects, 30, 39, Allowed, 0, 0);
        Run(weapons, objects, 40, press - 1, Allowed);
        weapons.Apply(new WeaponInput(press, Press, Healing, 1), objects);
        uint expiry = press + (InventoryStateFields.MaxFireBufferTime / PawnBlackboard.TimePerTick) + 1;
        Run(weapons, objects, press + 1, expiry + 2, 0);
        Run(weapons, objects, expiry + 3, expiry + 10, Allowed);

        // A press whose buffer ran out before the use was allowed starts nothing.
        Assert.Null(weapons.UseState);
        Assert.Equal((InventoryStateFields.BufferedPrimaryFireFlag, 0UL),
            (InventoryField(weapons, expiry - 1, objects, InventoryStateFields.FlagsField) & InventoryStateFields.BufferedPrimaryFireFlag,
                InventoryField(weapons, expiry, objects, InventoryStateFields.FlagsField) & InventoryStateFields.BufferedPrimaryFireFlag));
    }

    [Fact]
    public void The_firearm_takes_the_press_it_fires_on()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects, _, _) = Prepare(Bandage, 3);
        Run(weapons, objects, 30, 34, Allowed, 0, 0);
        weapons.Apply(new WeaponInput(35, Press, 0, 0), objects);

        Assert.Equal(1, weapons.ShotsFired);
        Assert.False(weapons.HeldItem.PrimaryUseBuffered);
        Assert.Equal(0UL, InventoryField(weapons, 35, objects, InventoryStateFields.FlagsField) & InventoryStateFields.BufferedPrimaryFireFlag);
        Assert.Equal(Time(36), InventoryField(weapons, 35, objects, InventoryStateFields.BufferedFireStartTickField));
    }

    [Fact]
    public void The_use_walks_blocks_sprinting_and_tags_the_primary_use_from_its_start_frame_to_its_completion_frame()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects, HealingItemDefinition item, _) = Prepare(Bandage, 3);
        uint completion = Start + Frames(item.HoldDuration);
        Draw(weapons, objects);
        HeldItemState state = default;
        List<(bool Walk, int Timer, bool Tag)> seen = [];
        for (uint frame = Start - 1; frame <= completion + 3; frame++)
        {
            if (frame >= Start)
            {
                weapons.Apply(new WeaponInput(frame, frame == Start ? Press : Hold, Healing, 1), objects);
            }

            // The primary control is held and allowed on every frame, before the use too.
            state = HeldItemMovement.Step(state, weapons.HeldItem with { FireDown = true, AllowPrimary = true }, frame * PawnBlackboard.TickSeconds,
                PawnBlackboard.TickSeconds);
            seen.Add((state.ForceWalk, state.UseSprintBlockTimer, state.PrimaryUseTag));
        }

        Assert.Equal(
        [
            (false, 0, false),
            .. Enumerable.Repeat((true, 42, true), (int)(completion - Start + 1)),
            (false, 22, false),
            (false, 2, false),
            (false, 0, false),
        ], seen);
    }

    [Fact]
    public void Releasing_the_control_before_the_hold_time_ends_the_use_without_taking_an_item()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects, _, Guid id) = Prepare(Bandage, 3);
        Draw(weapons, objects);
        weapons.Apply(new WeaponInput(Start, Press, Healing, 1), objects);
        Run(weapons, objects, Start + 1, Start + 5, Hold);
        Run(weapons, objects, Start + 6, Start + 200, Allowed);

        Assert.Equal(new ItemUseState(id, false, ItemUseProtocol.InputReleasedEndUseReason), weapons.UseState);
        Assert.Equal(3, Belt(inventory, id)!.Amount);
        Assert.Empty(weapons.TakeCompletedUses());
        Assert.Equal((ulong)ItemUseProtocol.InputReleasedEndUseReason, Field(Node(weapons, Start + 6, objects), QuickItemNodes.PlainItemNodeLastEndUseReasonField));
    }

    [Fact]
    public void Running_repair_lifts_the_forced_walk_of_a_shield_recharger_only_for_an_eligible_shield()
    {
        HealingItemDefinition recharger = Shield();
        long rechargerAsset = TestGameData.Data.Items.ByTechnicalName[recharger.TechnicalName].AssetId;
        RaidInventory equippedShield = new(TestGameData.Items, AddBeltItem(ShieldTests.WithShield(WeaponTests.WithWeapons()), 0, rechargerAsset, 2));
        ContainerItem?[] equippedSlots = [.. equippedShield.Containers[equippedShield.Loadout].Items];
        Guid equippedId = equippedShield.Containers[equippedShield.Belt].Items[0]!.Id;
        Dictionary<Guid, ulong> equippedObjects = new()
        {
            [equippedSlots[InventoryBlackboard.Firearm1Slot]!.Id] = Ferro,
            [equippedSlots[InventoryBlackboard.UnarmedSlot]!.Id] = Unarmed,
            [equippedId] = Healing,
        };
        RaidWeapons shieldWeapons = new(equippedShield, TestGameData.Data, () => new RaiderVitals(100, 100, false, 10, 40, false, false))
        {
            CanMobileRepair = true,
        };
        Assert.True(equippedShield.ShieldType?.AllowMobileRepair);
        Draw(shieldWeapons, equippedObjects);
        shieldWeapons.Apply(new WeaponInput(Start, Press, Healing, 1), equippedObjects);
        Assert.Equal(new ItemUseState(equippedId, true, null), shieldWeapons.UseState);
        Assert.True(shieldWeapons.HeldItem.ShieldRecharger);
        Assert.True(shieldWeapons.HeldItem.AllowMobileRepair);
        HeldItemState shieldState = HeldItemMovement.Step(default, shieldWeapons.HeldItem with { FireDown = true, AllowPrimary = true },
            Start * PawnBlackboard.TickSeconds, PawnBlackboard.TickSeconds);
        Assert.False(shieldState.ForceWalk);
        Assert.Equal(42, shieldState.UseSprintBlockTimer);
        Assert.False(HeldItemMovement.AllowsSprint(shieldState, null, sprintPressed: true));

        // Without an eligible shield equipped, Running Repair does not lift the forced walk.
        (RaidInventory noShieldInventory, _, Dictionary<Guid, ulong> noShieldObjects, _, Guid noShieldId) = Prepare(Shield, 2);
        RaidWeapons noShieldWeapons = new(noShieldInventory, TestGameData.Data, () => new RaiderVitals(100, 100, false, 10, 40, false, false))
        {
            CanMobileRepair = true,
        };
        Assert.False(noShieldInventory.ShieldType?.AllowMobileRepair == true);
        Draw(noShieldWeapons, noShieldObjects);
        noShieldWeapons.Apply(new WeaponInput(Start, Press, Healing, 1), noShieldObjects);
        Assert.Equal(new ItemUseState(noShieldId, true, null), noShieldWeapons.UseState);
        Assert.True(noShieldWeapons.HeldItem.ShieldRecharger);
        Assert.False(noShieldWeapons.HeldItem.AllowMobileRepair);
        HeldItemState noShieldState = HeldItemMovement.Step(default, noShieldWeapons.HeldItem with { FireDown = true, AllowPrimary = true },
            Start * PawnBlackboard.TickSeconds, PawnBlackboard.TickSeconds);
        Assert.True(noShieldState.ForceWalk);
        Assert.Equal(42, noShieldState.UseSprintBlockTimer);
        Assert.False(HeldItemMovement.AllowsSprint(noShieldState, null, sprintPressed: true));

        (RaidInventory bandageInventory, _, Dictionary<Guid, ulong> bandageObjects, _, _) = Prepare(Bandage, 2);
        RaidWeapons bandageWeapons = new(bandageInventory, TestGameData.Data) { CanMobileRepair = true };
        Draw(bandageWeapons, bandageObjects);
        bandageWeapons.Apply(new WeaponInput(Start, Press, Healing, 1), bandageObjects);
        Assert.False(bandageWeapons.HeldItem.ShieldRecharger);
        Assert.False(bandageWeapons.HeldItem.AllowMobileRepair);
        HeldItemState bandageState = HeldItemMovement.Step(default, bandageWeapons.HeldItem with { FireDown = true, AllowPrimary = true },
            Start * PawnBlackboard.TickSeconds, PawnBlackboard.TickSeconds);
        Assert.True(bandageState.ForceWalk);
        Assert.Equal(42, bandageState.UseSprintBlockTimer);
        Assert.False(HeldItemMovement.AllowsSprint(bandageState, null, sprintPressed: true));
    }

    [Fact]
    public void Putting_the_item_away_cancels_the_use()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects, _, Guid id) = Prepare(Bandage, 3);
        Draw(weapons, objects);
        weapons.Apply(new WeaponInput(Start, Press, Healing, 1), objects);
        Assert.Equal(new ItemUseState(id, true, null), weapons.UseState);
        weapons.Apply(new WeaponInput(Start + 1, Hold, Ferro, 2), objects);

        Assert.Equal(new ItemUseState(id, false, ItemEndUseReason.Cancelled), weapons.UseState);
        Run(weapons, objects, Start + 2, Start + 200, Hold, Ferro, 2);
        Assert.Equal(3, Belt(inventory, id)!.Amount);
        Assert.Empty(weapons.TakeCompletedUses());
    }

    [Fact]
    public void The_clients_cancel_ends_the_use_with_the_next_input_frame()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects, _, Guid id) = Prepare(Bandage, 3);
        Draw(weapons, objects);
        weapons.Apply(new WeaponInput(Start, Press, Healing, 1), objects);
        weapons.CancelUse(id);
        Assert.True(weapons.UseState!.Value.BeingUsed);
        Run(weapons, objects, Start + 1, Start + 200, Hold);

        Assert.Equal(new ItemUseState(id, false, ItemEndUseReason.Cancelled), weapons.UseState);
        Assert.Equal(3, Belt(inventory, id)!.Amount);
        Assert.Empty(weapons.TakeCompletedUses());
    }

    [Fact]
    public void A_shield_item_does_not_start_on_a_full_shield()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects, _, Guid id) =
            Prepare(Shield, 2, () => new RaiderVitals(50, 100, false, 40, 40, false, false));
        Draw(weapons, objects);
        Run(weapons, objects, Start, Start + 200, Press);

        Assert.Null(weapons.UseState);
        Assert.Equal(2, Belt(inventory, id)!.Amount);
        Assert.Empty(weapons.TakeCompletedUses());
    }

    [Fact]
    public void Using_the_last_item_of_a_stack_empties_its_slot_and_brings_the_gun_back()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects, HealingItemDefinition item, Guid id) = Prepare(Bandage, 1);
        uint completion = Start + Frames(item.HoldDuration);
        Draw(weapons, objects);
        weapons.Apply(new WeaponInput(Start, Press, Healing, 1), objects);
        Run(weapons, objects, Start + 1, completion, Hold);

        Assert.Single(weapons.TakeCompletedUses());
        Assert.Null(Belt(inventory, id));
        Assert.Null(weapons.Firearm);

        // The next frame shows the used-up item still in hand, with the Ferro wanted; the one after starts to put it away.
        uint gone = completion + 1;
        weapons.Apply(new WeaponInput(gone, Allowed, Healing, 1), objects);
        PendulumVariable node = Node(weapons, gone, objects);
        Assert.Equal(Signed(0), Field(node, QuickItemNodes.PlainItemNodeCountField));
        Assert.Equal(1UL << QuickItemNodes.InvalidBit, Field(node, QuickItemNodes.PlainItemNodeUseBitsField));
        Assert.Equal((ulong)node.Slot, InventoryField(weapons, gone, objects, WeaponProtocol.InventoryCurrentField));
        Assert.Equal((ulong)WeaponProtocol.FirstWeaponSlot, InventoryField(weapons, gone, objects, WeaponProtocol.InventoryTargetField));
        Assert.Equal((ulong)WeaponProtocol.EquipPhaseIdle, InventoryField(weapons, gone, objects, WeaponProtocol.InventoryEquipPhaseField));

        double putAway = TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].UnequipSeconds;
        uint drawn = gone + 1 + Frames(putAway);
        uint idle = drawn + Frames(TestGameData.Items.FerroI.ReEquipFromItemSeconds);
        Run(weapons, objects, gone + 1, drawn - 1, Allowed);
        Assert.Equal((ulong)WeaponProtocol.EquipPhaseUnequipping, InventoryField(weapons, gone + 1, objects, WeaponProtocol.InventoryEquipPhaseField));
        Assert.Equal((ulong)WeaponProtocol.EquipPhaseUnequipping, InventoryField(weapons, drawn - 1, objects, WeaponProtocol.InventoryEquipPhaseField));
        Assert.Equal((ulong)WeaponProtocol.FirstWeaponSlot, InventoryField(weapons, drawn - 1, objects, WeaponProtocol.InventoryOffhandField));
        Run(weapons, objects, drawn, idle, Allowed);
        Assert.Equal((ulong)WeaponProtocol.EquipPhaseEquipping, InventoryField(weapons, drawn, objects, WeaponProtocol.InventoryEquipPhaseField));
        Assert.Equal((ulong)WeaponProtocol.EquipPhaseIdle, InventoryField(weapons, idle, objects, WeaponProtocol.InventoryEquipPhaseField));
        Assert.Equal((ulong)WeaponProtocol.FirstWeaponSlot, InventoryField(weapons, idle, objects, WeaponProtocol.InventoryCurrentField));
        Assert.Equal((ulong)WeaponProtocol.NoItemHandle, InventoryField(weapons, idle, objects, WeaponProtocol.InventoryOffhandField));
        Assert.DoesNotContain(weapons.Variables(idle, objects), variable => variable.DescriptorId == QuickItemNodes.PlainItemNodeDescriptor);
        Assert.NotNull(weapons.Firearm);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(1, 0)]
    public void Dropping_the_stack_right_after_a_use_completes_still_costs_the_used_item(long carried, int dropped)
    {
        HealingItemDefinition item = Bandage();
        ScriptedPlayer session = new(loadout: AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].AssetId, carried));
        session.Possess();
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth / 2);
        RaidInventory inventory = session.Member.Inventory;
        Guid id = inventory.Containers[inventory.Belt].Items[0]!.Id;
        double now = 100;
        for (uint latest = 33; latest <= 39; latest += 3)
        {
            Step(latest - 3, latest, 0);
            // The items' links take a tick more than the frames.
            session.AcknowledgeSent();
            session.Service(now += 0.05);
        }

        session.Equip(40, session.Player.HeldItems[id], 1);
        for (uint latest = 42; latest <= 75; latest += 3)
        {
            Step(latest - 3, latest, Allowed);
        }

        Assert.Equal(1, session.Member.Weapons.QuickItemRequests);
        uint frame = 76;
        Step(frame - 1, frame, Press);
        while (session.Member.Weapons.CompletedItemUses == 0)
        {
            Assert.True(frame < 1000, "The use never completed.");
            frame++;
            Step(frame - 1, frame, Hold);
        }

        ItemContainerSlot slot = new(new ItemContainerHandle(inventory.Belt, 0), 0);
        // The packet with the next input frame, before which the node still shows the used item, also drops the stack.
        Step(frame, frame + 1, Hold, new InventoryCommand(InventoryCommandType.DropItem, slot, slot, 0, new ItemContainerHandle(-1, ushort.MaxValue)));
        Step(frame + 1, frame + 2, Hold);

        Assert.Null(Belt(inventory, id));
        Assert.Equal(dropped, session.Raid.Pickups.All.Where(pickup => pickup.Item.Id == id).Sum(pickup => pickup.Item.Amount));
        return;

        void Step(uint from, uint to, ulong flags, InventoryCommand? command = null)
        {
            session.AcknowledgeSent();
            session.Input(from, to, position: session.Member.Spawn.Location, inventory: command, weaponFlags: flags);
            session.Service(now += 0.05);
        }
    }

    [Fact]
    public void The_clients_cancel_call_on_the_item_object_ends_a_running_use_and_the_item_object_shows_it()
    {
        HealingItemDefinition item = Bandage();
        ScriptedPlayer session = new(loadout: AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].AssetId, 3));
        session.Possess();
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth / 2);
        RaidInventory inventory = session.Member.Inventory;
        Guid id = inventory.Containers[inventory.Belt].Items[0]!.Id;
        ulong itemObject = session.Player.HeldItems[id];
        double now = 100;
        for (uint latest = 33; latest <= 39; latest += 3)
        {
            session.AcknowledgeSent();
            session.Input(latest - 3, latest, position: session.Member.Spawn.Location);
            session.Service(now += 0.1);
            session.AcknowledgeSent();
            session.Service(now += 0.1);
        }

        session.Equip(40, itemObject, 1);
        for (uint latest = 42; latest <= 75; latest += 3)
        {
            session.AcknowledgeSent();
            session.Input(latest - 3, latest, position: session.Member.Spawn.Location, weaponFlags: Allowed);
            session.Service(now += 0.1);
        }

        Assert.Equal(1, session.Member.Weapons.QuickItemRequests);
        session.Sent.Clear();
        for (uint latest = 76; latest <= 80; latest++)
        {
            session.AcknowledgeSent();
            session.Input(latest - 1, latest, position: session.Member.Spawn.Location, weaponFlags: latest == 76 ? Press : Hold);
            session.Service(now += 0.05);
        }

        Assert.Equal(new ItemUseState(id, true, null), session.Member.Weapons.UseState);
        Assert.Equal(1, Sent(new ItemUseState(id, true, null)));

        RpcCodec calls = session.Raid.State.Replication.Calls(session.Raid.State.Objects([]));
        session.SubobjectCall(ChannelLayout.Controller, itemObject, calls.Call(ClassPaths.ItemBase, FunctionNames.ServerCancelUse, new Dictionary<string, object?>(), RpcDirection.Server));
        for (uint latest = 81; latest <= 84; latest++)
        {
            session.AcknowledgeSent();
            session.Input(latest - 1, latest, position: session.Member.Spawn.Location, weaponFlags: Hold);
            session.Service(now += 0.05);
        }

        ItemUseState cancelled = new(id, false, ItemEndUseReason.Cancelled);
        Assert.Equal(cancelled, session.Member.Weapons.UseState);
        Assert.Equal(1, Sent(cancelled));
        Assert.DoesNotContain(session.Channels.IgnoredCalls.Keys, name => name.StartsWith("subobject:", StringComparison.Ordinal) || name.StartsWith("item:", StringComparison.Ordinal));
        Assert.Equal(3, Belt(inventory, id)!.Amount);
        return;

        int Sent(ItemUseState state)
        {
            ulong itemClass = session.Raid.Imports.Classes[session.Raid.Imports.HeldItemClasses[Belt(inventory, id)!.AssetIndex]];
            ChannelBunch expected = Bunches.Actor(ChannelLayout.Controller, session.Raid.State.ItemBeingUsedContent(session.Player, itemObject, itemClass, state).Write);
            return session.Sent.Count(bunch => bunch.Channel == ChannelLayout.Controller && bunch.PayloadBits == expected.PayloadBits
                && bunch.Payload.AsSpan().SequenceEqual(expected.Payload));
        }
    }

    [Fact]
    public void A_heal_over_time_follows_the_spawn_in_effect_in_the_active_effect_keys_and_the_healing_fields_encode()
    {
        ScriptedPlayer session = new();
        session.Possess();
        WorldState state = session.Raid.State;
        HealingItemDefinition item = Bandage();
        ActiveEffectKeys keys = ActiveEffectKeys.Initial;
        (_, keys) = state.SpawnInEffectAdded(session.Player, session.Raid.Imports.Classes.Values.First(), 1, keys);
        (_, keys) = state.SpawnInEffectRemoved(session.Player, keys);
        HealOverTime heal = HealingRules.StartHealOverTime(item, 30);
        SelfEffect effect = new(session.Raid.Imports.Classes.Values.First(), (float)heal.Duration, (float)HealingRules.HealOverTimePeriod);
        (_, ActiveEffectKeys added, int[] ids) = state.SelfEffectsAdded(session.Player, [effect], 5, keys);
        (_, ActiveEffectKeys removed) = state.EffectsRemoved(session.Player, ids, added);

        Assert.Equal((3, 4, 2, 2), (keys.BaseKey, added.Key, added.LastId, Assert.Single(ids)));
        Assert.Equal((5, 2), (removed.Key, removed.LastId));
        (string package, string className) = (WorldState.EffectClass(item.EffectClass!).Package, WorldState.EffectClass(item.EffectClass!).ClassName);
        Assert.Equal(item.EffectClass, $"{package}.{className}");
        Assert.True(state.HealingHealthContent(session.Player, heal.TargetValue, new ShieldRepairShown(40, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 1, 10, 40),
            null, false).Content.PayloadBits > 0);
        Assert.True(state.HealingHealthContent(session.Player, 0, null, null, true).Content.PayloadBits > 0);
    }

    [Fact]
    public void A_shield_repair_sends_the_members_that_differ_from_the_repair_before_and_not_its_owner()
    {
        const string RepairState = PropertyNames.RepairOverTimeState;
        DateTime started = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ShieldRepairShown first = new(40, started, 1, 0, 40);
        ShieldRepairShown second = first with { TargetValue = 52.5, StartingArmorHealth = 12.5, StartedAt = started.AddMinutes(1) };

        Assert.Equal([PropertyNames.IsActive, PropertyNames.ArmorHealTargetValue, PropertyNames.UsedItemAssetId, PropertyNames.MaxArmorHealth, PropertyNames.StartDateTime],
            WorldState.HealingHealthValues(null, first, null, false).Keys.Select(Member));
        Assert.Equal([PropertyNames.IsActive, PropertyNames.ArmorHealTargetValue, PropertyNames.StartingArmorHealth, PropertyNames.StartDateTime],
            WorldState.HealingHealthValues(null, second, first, false).Keys.Select(Member));
        Assert.Equal(new Dictionary<string, object?> { [$"{RepairState}.{PropertyNames.IsActive}"] = false }, WorldState.HealingHealthValues(null, null, second, true));
        return;

        string Member(string path) => path.StartsWith($"{RepairState}.", StringComparison.Ordinal) ? path[(RepairState.Length + 1)..] : path;
    }

    [Fact]
    public void A_completion_effect_plays_on_the_inventory_with_only_the_effect_at_the_default_position()
    {
        const ulong Effect = 5853;
        ScriptedPlayer session = new();
        session.Possess();
        WorldState state = session.Raid.State;
        StableSubobjectContent call = state.ItemEffectCall(session.Player, Effect, HealingItemDefaults.FinishUseEffectSource);
        string effectType = state.Replication.Catalog.Property(ItemUseProtocol.ItemEffectParameter).TypePath!;
        (string function, Dictionary<string, object?> parameters) = state.Replication.Calls(new Dictionary<ulong, string> { [Effect] = effectType })
            .ReadCall(ClassPaths.InventoryComponent, call.Content, RpcDirection.Multicast);

        Assert.Equal(session.Player.Inventory, call.Guid);
        Assert.Equal(FunctionNames.MulticastPlaySeperateItemEffect, function);
        Assert.Equal((Effect, 0UL), ((ulong)parameters[PropertyNames.Effect]!, (ulong)parameters[PropertyNames.PositionSource]!));
        // Field 14, 18 payload bits: the effect's presence bit and id, and the default position's absent presence bit.
        BitReader bits = new(call.Content.Payload, call.Content.PayloadBits);
        Assert.Equal("011100100100111011101010110100", string.Concat(Enumerable.Range(0, (int)call.Content.PayloadBits).Select(_ => bits.ReadBit() ? '1' : '0')));
    }

    internal static HealingItemDefinition Bandage() =>
        Carried(item => item is { Kind: HealingEffectKind.Health, OverTime: true, HoldDuration: > 0, ConsumedOnUse: true, InfiniteUses: false, WalkOnPrimaryUse: true, EffectClass: not null }
            && TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].MaxStack >= 3);

    internal static HealingItemDefinition Shield() => Carried(item => item is { Kind: HealingEffectKind.Shield, HoldDuration: > 0, InfiniteUses: false }
        && TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].MaxStack >= 2);

    private static HealingItemDefinition Carried(Func<HealingItemDefinition, bool> match) =>
        TestGameData.Data.Items.HealingItems.First(item => match(item) && TestGameData.Items.Carried.ContainsKey(Index(item)));

    private static ushort Index(HealingItemDefinition item) => checked((ushort)TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].UsableIndex);

    private static (RaidInventory Inventory, RaidWeapons Weapons, Dictionary<Guid, ulong> Objects, HealingItemDefinition Item, Guid Id) Prepare(
        Func<HealingItemDefinition> pick, long amount, Func<RaiderVitals>? vitals = null)
    {
        HealingItemDefinition item = pick();
        RaidInventory inventory = new(TestGameData.Items, AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].AssetId, amount));
        ContainerItem?[] slots = [.. inventory.Containers[inventory.Loadout].Items];
        Guid id = inventory.Containers[inventory.Belt].Items[0]!.Id;
        Dictionary<Guid, ulong> objects = new()
        {
            [slots[InventoryBlackboard.Firearm1Slot]!.Id] = Ferro,
            [slots[InventoryBlackboard.UnarmedSlot]!.Id] = Unarmed,
            [id] = Healing,
        };
        return (inventory, new RaidWeapons(inventory, TestGameData.Data, vitals), objects, item, id);
    }

    internal static PlayerLoadout AddBeltItem(PlayerLoadout loadout, int slot, long asset, long amount)
    {
        InventoryItem branch = loadout.Items.Single(item => TestGameData.Items.Definitions.StandardBranch(item.GameAssetId) == TestGameData.Loadout.Branches.QuickUse);
        InventoryItem container = loadout.Items.Single(item => item.InstanceId == branch.Slots[0]);
        string target = container.Slots[slot];
        InventoryItem added = new(Guid.NewGuid().ToString("D"), asset, amount, [], 0, 0, "", "item", 0);
        return loadout with { Items = [.. loadout.Items.Select(item => item.InstanceId == target ? item with { Slots = [added.InstanceId] } : item), added] };
    }

    // The first idle frame of the draw that Draw makes.
    private static uint DrawnFrame()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects, _, _) = Prepare(Bandage, 3);
        Draw(weapons, objects);
        return Enumerable.Range(40, (int)(Start - 40)).Select(frame => (uint)frame)
            .First(frame => InventoryField(weapons, frame, objects, WeaponProtocol.InventoryEquipPhaseField) == WeaponProtocol.EquipPhaseIdle);
    }

    // The Ferro goes to the offhand and the item is drawn; it is idle well before the use starts.
    private static void Draw(RaidWeapons weapons, Dictionary<Guid, ulong> objects)
    {
        Run(weapons, objects, 30, 39, Allowed, 0, 0);
        Run(weapons, objects, 40, Start - 1, Allowed);
    }

    private static void Run(RaidWeapons weapons, Dictionary<Guid, ulong> objects, uint from, uint to, ulong flags, ulong target = Healing, byte change = 1)
    {
        for (uint frame = from; frame <= to; frame++)
        {
            weapons.Apply(new WeaponInput(frame, flags, target, change), objects);
        }
    }

    internal static PendulumVariable Node(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects) =>
        weapons.Variables(frame, objects).Single(variable => variable.DescriptorId == QuickItemNodes.PlainItemNodeDescriptor);

    private static ulong InventoryField(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects, int field) =>
        Field(weapons.Variables(frame, objects).Single(variable => variable.Slot == WeaponProtocol.InventorySlot), field);

    internal static ulong Field(PendulumVariable node, int field) =>
        PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], PendulumCodec.Default.Value(node.DescriptorId, node.Values));

    private static ContainerItem? Belt(RaidInventory inventory, Guid id) => inventory.Containers[inventory.Belt].Items.FirstOrDefault(item => item?.Id == id);

    private static ulong Signed(int value) => (uint)value ^ 0x80000000U;

    internal static ulong Time(uint frame) => PawnSlideState.TimeBias + (ulong)SnapHookUse.Time(frame);

    private static uint Frames(double seconds) => (uint)Math.Ceiling(Math.Round(seconds * PawnBlackboard.TimePerTick / PawnBlackboard.TickSeconds) / PawnBlackboard.TimePerTick);
}
