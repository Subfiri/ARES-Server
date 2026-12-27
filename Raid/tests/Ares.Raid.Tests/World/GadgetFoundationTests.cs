using System.Collections.Immutable;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>Covers the server-side gadget foundation: Photoelectric Cloak costs from game data, GrantedAbility exposure, shared SnapHookPower drain and ARC sight suppression.</summary>
public sealed class GadgetFoundationTests
{
    private const ulong PlayerTarget = 7;
    private const ulong GadgetHandle = 36;
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const double CloakActivationCost = 10;
    private const double CloakContinuousCost = 5;

    private static readonly Lazy<GameDataContent> s_content = new(ReadBaseContent, LazyThreadSafetyMode.ExecutionAndPublication);

    private static GameDataContent ReadBaseContent()
    {
        System.Reflection.MethodInfo read = typeof(GameDataSet).Assembly
            .GetType("Ares.Common.GameData.GameDataReader", throwOnError: true)!
            .GetMethod("Read", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!;
        return (GameDataContent)read.Invoke(null, [GameDataDirectory.Open(TestGameData.Data.Source!), MapSelection.Only(GameNames.Maps.Dam)])!;
    }

    [Fact]
    public void Supported_gadgets_include_only_photoelectric_cloak()
    {
        Assert.Equal([GadgetCatalog.PhotoelectricCloakTechnicalName], GadgetCatalog.KindsByTechnicalName.Keys);
        Assert.DoesNotContain(GadgetCatalog.KindsByTechnicalName.Keys, name => name.Contains("Binocular", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(GadgetCatalog.KindsByTechnicalName.Keys, name => name.Contains("Noise", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Gadget_definition_defaults_match_game_classes()
    {
        GadgetItemDefinition extracted = new("DA_Test", "/Game/Test", 50, 10, null);
        Assert.Equal(0.35, extracted.ActivationDelay, precision: 6);
        Assert.False(extracted.CancelAbilityOnStopUse);
        Assert.True(extracted.ShouldAutomaticallyConsumeActivationCost);
        Assert.True(extracted.StopUsingItemWhenAbilityEnds);

        GadgetDefinition runtime = new("DA_Test", GadgetKind.PhotoelectricCloak, 50, 10, SuppressesArcSight: false);
        Assert.Equal(0.35, runtime.ActivationDelaySeconds, precision: 6);
        Assert.False(runtime.CancelAbilityOnStopUse);
        Assert.True(runtime.ShouldAutomaticallyConsumeActivationCost);
        Assert.True(runtime.StopUsingItemWhenAbilityEnds);
    }

    [RealDataFact]
    public void Cloak_item_exists_in_game_data_and_is_not_registered_without_gadget_table_row()
    {
        Assert.True(TestGameData.Data.Items.ByTechnicalName.TryGetValue(GadgetCatalog.PhotoelectricCloakTechnicalName, out ItemDefinition? item));
        ushort index = checked((ushort)item.UsableIndex);
        if (TestGameData.Data.Items.GadgetItemsByTechnicalName.TryGetValue(GadgetCatalog.PhotoelectricCloakTechnicalName, out GadgetItemDefinition? extracted))
        {
            GadgetDefinition cloak = Assert.Contains(index, TestGameData.Items.Gadgets);
            Assert.Equal(extracted.ActivationCost, cloak.ActivationCost, precision: 6);
            Assert.Equal(extracted.ContinuousCost, cloak.DrainPerSecond, precision: 6);
            Assert.Equal(extracted.GrantedAbility, cloak.GrantedAbility);
            Assert.Equal(extracted.UseDynamicActivationCost, cloak.UseDynamicActivationCost);
            Assert.Equal(extracted.UseActivationDelay, cloak.UseActivationDelay);
            Assert.Equal(extracted.ActivationDelay, cloak.ActivationDelaySeconds, precision: 6);
            Assert.Equal(extracted.ShouldAutomaticallyConsumeActivationCost, cloak.ShouldAutomaticallyConsumeActivationCost);
            Assert.Equal(extracted.CancelAbilityOnStopUse, cloak.CancelAbilityOnStopUse);
            Assert.Equal(extracted.StopUsingItemWhenAbilityEnds, cloak.StopUsingItemWhenAbilityEnds);
        }
        else
        {
            Assert.DoesNotContain(index, TestGameData.Items.Gadgets.Keys);
        }
    }

    [RealDataFact]
    public void Photoelectric_cloak_drains_shared_gadget_power_leaves_durability_untouched_and_recharges_on_release()
    {
        GadgetItemDefinition extracted = TestGameData.Data.Items.GadgetItemsByTechnicalName[GadgetCatalog.PhotoelectricCloakTechnicalName];
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 1.0, DefaultCloakItem() with { CancelAbilityOnStopUse = true });
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        Assert.False(weapons.Cloaked);
        Assert.Null(weapons.ActiveGadget);
        Assert.Equal(SnapHookParameters.PowerMaximum, weapons.GadgetPower, precision: 6);

        // Activation frame charges ActivationCost (10) from shared gadget power and exposes GrantedAbility.
        // Without an explicit delay field in gadget-items.json, the default 0.35s ActivationDelay holds off continuous drain.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);
        Assert.True(weapons.GadgetActivating);
        Assert.Equal(GadgetKind.PhotoelectricCloak, weapons.ActiveGadget?.Kind);
        Assert.Equal(extracted.GrantedAbility, weapons.ActiveGadget?.GrantedAbility);
        double afterActivation = weapons.GadgetPower;
        Assert.Equal(SnapHookParameters.PowerMaximum - CloakActivationCost, afterActivation, precision: 6);
        Assert.Equal(1.0, BeltItem(inventory, cloakId).Durability, precision: 6);

        // Wait through the default 0.35s activation delay until drain starts.
        int delayFrames = (int)SimulationUnits.Frames(extracted.ActivationDelay);
        for (int step = 0; step < delayFrames; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        }

        Assert.True(weapons.Cloaked);
        Assert.False(weapons.GadgetActivating);
        double beforeDrainTick = weapons.GadgetPower;

        // Next held frame drains ContinuousCost (5/s) with recharge paused while active.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        Assert.True(weapons.Cloaked);
        double afterDrainTick = weapons.GadgetPower;
        Assert.Equal(beforeDrainTick - (CloakContinuousCost * PawnBlackboard.TickSeconds), afterDrainTick, precision: 6);
        Assert.Equal(1.0, BeltItem(inventory, cloakId).Durability, precision: 6);

        // Release stops cloak; gadget power resumes recharging on the following frame.
        frame++;
        weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        Assert.False(weapons.Cloaked);
        double atRelease = weapons.GadgetPower;

        frame++;
        weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        Assert.Equal(atRelease + (SnapHookParameters.PowerRechargePerSecond * PawnBlackboard.TickSeconds), weapons.GadgetPower, precision: 6);
        Assert.Equal(1.0, BeltItem(inventory, cloakId).Durability, precision: 6);
    }

    [RealDataFact]
    public void Photoelectric_cloak_deactivates_when_power_hits_zero_and_refuses_activation_below_cost()
    {
        GadgetItemDefinition heavyDrain = DefaultCloakItem() with
        {
            ActivationCost = 95,
            ContinuousCost = 200,
            ActivationDelay = 0,
            CancelAbilityOnStopUse = true,
        };
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 1.0, heavyDrain);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);
        Assert.Equal(5, weapons.GadgetPower, precision: 6);

        // Hold until power hits 0 and cloak deactivates automatically.
        for (int step = 0; step < 5 && weapons.Cloaked; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        }

        Assert.Equal(0, weapons.GadgetPower, precision: 6);
        Assert.False(weapons.Cloaked);
        Assert.Null(weapons.ActiveGadget);

        // Next frame recharges slightly, still far below 95 activation cost: refuses activation.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.False(weapons.Cloaked);
        Assert.Null(weapons.ActiveGadget);
    }

    [RealDataFact]
    public void Photoelectric_cloak_deactivates_on_release_cancel_or_fire_block()
    {
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 1.0, DefaultCloakItem() with { CancelAbilityOnStopUse = true });
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);

        // Release stops cloak.
        frame++;
        weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        Assert.False(weapons.Cloaked);

        // Reactivate then fire-block stops cloak.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: false, fireBlocked: true), objects);
        Assert.False(weapons.Cloaked);

        // Reactivate then cancel stops cloak.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);
        weapons.CancelUse(cloakId);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        Assert.False(weapons.Cloaked);
    }

    [Fact]
    public void Arc_awareness_suppresses_visual_sight_while_cloaked_but_detects_after_uncloaking()
    {
        ArcAwareness wasp = new(ArcAiStates.Wasp);
        ArcPose pose = new(new Vector3D(0, 0, 500), default, 0, 0, true);
        ArcSensedPlayer cloaked = new(PlayerTarget, new Vector3D(1000, 0, 0), default, CharacterStance.Stand, false, LocoMode.Still, 0)
        {
            Status = PlayerStateStatus.Alive,
            Cloaked = true,
        };

        for (int tick = 1; tick <= 30; tick++)
        {
            wasp.Look(pose, [cloaked], null, tick * 0.1);
        }

        Assert.Equal(ArcAiState.Idle, wasp.Alertness);
        Assert.Equal(0, wasp.Awareness);

        // Once uncloaked, the ARC spots the player directly in front of it.
        ArcSensedPlayer visible = cloaked with { Cloaked = false };
        for (int tick = 31; tick <= 90; tick++)
        {
            wasp.Look(pose, [visible], null, tick * 0.1);
        }

        Assert.True(wasp.Awareness > 0);
        Assert.Equal(PlayerTarget, wasp.Target);
    }

    [RealDataFact]
    public void Gadget_activation_delay_waits_and_cancels_cleanly_on_early_release()
    {
        GadgetItemDefinition delayed = DefaultCloakItem() with
        {
            UseActivationDelay = true,
            ActivationDelay = PawnBlackboard.TickSeconds * 2.5,
            CancelAbilityOnStopUse = true,
        };
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 1.0, delayed);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.GadgetActivating);
        Assert.True(weapons.Cloaked);
        Assert.Equal(SnapHookParameters.PowerMaximum, weapons.GadgetPower, precision: 6);

        // Releasing before delay completes cancels without charging activation cost.
        frame++;
        weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        Assert.False(weapons.GadgetActivating);
        Assert.False(weapons.Cloaked);
        Assert.Equal(SnapHookParameters.PowerMaximum, weapons.GadgetPower, precision: 6);

        // Holding through the delay charges ActivationCost and starts the drain on the same tick.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.GadgetActivating);
        for (int step = 0; step < 3 && weapons.GadgetActivating; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        }

        Assert.False(weapons.GadgetActivating);
        Assert.True(weapons.Cloaked);
        Assert.Equal(SnapHookParameters.PowerMaximum - CloakActivationCost - (CloakContinuousCost * PawnBlackboard.TickSeconds), weapons.GadgetPower, precision: 6);
    }

    [RealDataFact]
    public void Gadget_still_charges_activation_cost_when_dynamic_cost_flag_is_set_but_skips_when_manual_consume()
    {
        GadgetItemDefinition dynamicCost = DefaultCloakItem() with { UseDynamicActivationCost = true, CancelAbilityOnStopUse = true };
        (RaidInventory invDynamic, Guid idDynamic) = CreateWithCloak(durability: 1.0, dynamicCost);
        RaidWeapons weaponsDynamic = new(invDynamic, TestGameData.Data);
        Dictionary<Guid, ulong> objectsDynamic = new() { [idDynamic] = GadgetHandle };

        uint frame = DrawItem(weaponsDynamic, objectsDynamic, 1);
        frame++;
        weaponsDynamic.Apply(Primary(frame, fireDown: true, firePressed: true), objectsDynamic);
        Assert.True(weaponsDynamic.Cloaked);
        Assert.Equal(SnapHookParameters.PowerMaximum - CloakActivationCost, weaponsDynamic.GadgetPower, precision: 6);

        GadgetItemDefinition manualConsume = DefaultCloakItem() with { ShouldAutomaticallyConsumeActivationCost = false, CancelAbilityOnStopUse = true };
        (RaidInventory invManual, Guid idManual) = CreateWithCloak(durability: 1.0, manualConsume);
        RaidWeapons weaponsManual = new(invManual, TestGameData.Data);
        Dictionary<Guid, ulong> objectsManual = new() { [idManual] = GadgetHandle };

        frame = DrawItem(weaponsManual, objectsManual, 1);
        frame++;
        weaponsManual.Apply(Primary(frame, fireDown: true, firePressed: true), objectsManual);
        Assert.True(weaponsManual.Cloaked);
        Assert.Equal(SnapHookParameters.PowerMaximum, weaponsManual.GadgetPower, precision: 6);
    }

    [RealDataFact]
    public void Gadget_respects_cancel_on_stop_use_and_stop_item_when_ability_ends()
    {
        GadgetItemDefinition toggleLike = DefaultCloakItem() with
        {
            ActivationCost = 80,
            ContinuousCost = 200,
            ActivationDelay = 0,
            CancelAbilityOnStopUse = false,
            StopUsingItemWhenAbilityEnds = false,
        };
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 1.0, toggleLike);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);

        // Releasing fire keeps the gadget active when bCancelAbilityOnStopUse is false.
        frame++;
        weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        Assert.True(weapons.Cloaked);

        // Drain to zero: cloak ends, and GadgetUseStopped stays false when bStopUsingItemWhenAbilityEnds is false.
        for (int step = 0; step < 5 && weapons.Cloaked; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        }

        Assert.False(weapons.Cloaked);
        Assert.False(weapons.GadgetUseStopped);
    }

    private static GadgetItemDefinition DefaultCloakItem() =>
        TestGameData.Data.Items.GadgetItemsByTechnicalName[GadgetCatalog.PhotoelectricCloakTechnicalName];

    private static (RaidInventory Inventory, Guid ItemId) CreateWithCloak(double durability, GadgetItemDefinition? overrideDefinition = null)
    {
        ItemDefinition item = TestGameData.Data.Items.ByTechnicalName[GadgetCatalog.PhotoelectricCloakTechnicalName];
        RaidItems items;
        if (overrideDefinition is null)
        {
            items = TestGameData.Items;
        }
        else
        {
            GameDataContent content = s_content.Value;
            ImmutableArray<GadgetItemDefinition> gadgets =
            [
                .. content.GadgetItems.Where(entry => entry.TechnicalName != GadgetCatalog.PhotoelectricCloakTechnicalName),
                overrideDefinition,
            ];
            items = new RaidItems(GameDataSet.Create(content with { GadgetItems = gadgets }), ShippedContent.Value);
        }
        PlayerLoadout baseLoadout = InventoryTests.StandardLoadout();
        InventoryItem branch = baseLoadout.Items.Single(entry => items.Definitions.StandardBranch(entry.GameAssetId) == TestGameData.Loadout.Branches.QuickUse);
        InventoryItem container = baseLoadout.Items.Single(entry => entry.InstanceId == branch.Slots[0]);
        string target = container.Slots[0];
        Guid id = Guid.NewGuid();
        InventoryItem gadget = new(id.ToString("D"), item.AssetId, 1, [], durability * 100, 100, "", "gadget", 0);
        PlayerLoadout loadout = baseLoadout with
        {
            Items = [.. baseLoadout.Items.Select(entry => entry.InstanceId == target ? entry with { Slots = [gadget.InstanceId] } : entry), gadget],
        };
        return (new RaidInventory(items, loadout), id);
    }

    private static ContainerItem BeltItem(RaidInventory inventory, Guid id) =>
        inventory.Containers[inventory.Belt].Items.Single(item => item?.Id == id)!;

    private static uint DrawItem(RaidWeapons weapons, Dictionary<Guid, ulong> objects, uint startFrame)
    {
        weapons.Apply(new WeaponInput(startFrame, Allowed, GadgetHandle, 1), objects);
        uint frame = startFrame;
        // Putting the hands away and drawing the cloak takes 0.55 s.
        for (int step = 0; step < 60; step++)
        {
            frame++;
            weapons.Apply(new WeaponInput(frame, Allowed, GadgetHandle, 1), objects);
        }

        return frame;
    }

    private static WeaponInput Primary(uint frame, bool fireDown, bool firePressed, bool fireBlocked = false)
    {
        ulong flags = Allowed;
        if (fireDown)
        {
            flags |= 1UL << WeaponProtocol.FireDownBit;
        }

        if (firePressed)
        {
            flags |= 1UL << WeaponProtocol.FirePressedBit;
        }

        if (fireBlocked)
        {
            flags |= 1UL << WeaponProtocol.FireBlockedBit;
        }

        return new WeaponInput(frame, flags, GadgetHandle, 1);
    }
}
