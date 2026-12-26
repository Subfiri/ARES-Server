using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>Covers the server-side gadget foundation: Photoelectric Cloak costs from game data, GrantedAbility exposure, belt wear and ARC sight suppression.</summary>
public sealed class GadgetFoundationTests
{
    private const ulong PlayerTarget = 7;
    private const ulong GadgetHandle = 36;
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const double CloakActivationCost = 10;
    private const double CloakContinuousCost = 5;
    private const double CloakActivationFraction = CloakActivationCost / GadgetCatalog.MaxEnergy;
    private const double CloakDrainPerSecond = CloakContinuousCost / GadgetCatalog.MaxEnergy;
    private const string CloakAbilityClass = "/Game/Pioneer/Items/Gadgets/ARCFriendifierV2/GA_Gadget_ARCFriendifierV2.GA_Gadget_ARCFriendifierV2_C";

    [Fact]
    public void Supported_gadgets_include_only_photoelectric_cloak()
    {
        Assert.Equal([GadgetCatalog.PhotoelectricCloakTechnicalName], GadgetCatalog.KindsByTechnicalName.Keys);
        Assert.DoesNotContain(GadgetCatalog.KindsByTechnicalName.Keys, name => name.Contains("Binocular", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(GadgetCatalog.KindsByTechnicalName.Keys, name => name.Contains("Noise", StringComparison.OrdinalIgnoreCase));
    }

    [RealDataFact]
    public void Cloak_item_exists_in_game_data_and_is_not_registered_without_gadget_table_row()
    {
        Assert.True(TestGameData.Data.Items.ByTechnicalName.TryGetValue(GadgetCatalog.PhotoelectricCloakTechnicalName, out ItemDefinition? item));
        ushort index = checked((ushort)item.UsableIndex);
        if (TestGameData.Data.Items.GadgetItemsByTechnicalName.TryGetValue(GadgetCatalog.PhotoelectricCloakTechnicalName, out GadgetItemDefinition? extracted))
        {
            GadgetDefinition cloak = Assert.Contains(index, TestGameData.Items.Gadgets);
            Assert.Equal(extracted.ActivationCost / GadgetCatalog.MaxEnergy, cloak.ActivationCost, precision: 6);
            Assert.Equal(extracted.ContinuousCost / GadgetCatalog.MaxEnergy, cloak.DrainPerSecond, precision: 6);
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
    public void Wear_belt_item_clamps_to_zero_updates_version_and_validates_arguments()
    {
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 0.4);
        uint initialVersion = inventory.Version;

        Assert.Throws<ArgumentOutOfRangeException>(() => inventory.WearBeltItem(cloakId, -0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => inventory.WearBeltItem(cloakId, double.NaN));
        Assert.False(inventory.WearBeltItem(cloakId, 0));
        Assert.False(inventory.WearBeltItem(Guid.NewGuid(), 0.1));
        Assert.Equal(initialVersion, inventory.Version);

        Assert.True(inventory.WearBeltItem(cloakId, 0.15));
        Assert.Equal(0.25, BeltItem(inventory, cloakId).Durability, precision: 6);
        Assert.Equal(initialVersion + 1, inventory.Version);

        Assert.True(inventory.WearBeltItem(cloakId, 1.0));
        Assert.Equal(0, BeltItem(inventory, cloakId).Durability, precision: 6);
        Assert.Equal(initialVersion + 2, inventory.Version);

        Assert.False(inventory.WearBeltItem(cloakId, 0.1));
        Assert.Equal(initialVersion + 2, inventory.Version);
    }

    [RealDataFact]
    public void Photoelectric_cloak_charges_activation_cost_exposes_ability_drains_and_deactivates_on_depletion()
    {
        const double StartDurability = CloakActivationFraction + (CloakDrainPerSecond * PawnBlackboard.TickSeconds * 3.5);
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: StartDurability);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        Assert.False(weapons.Cloaked);
        Assert.Null(weapons.ActiveGadget);

        // Activation frame charges ActivationCost (10 / 100 = 0.10) and exposes GrantedAbility.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);
        Assert.Equal(GadgetKind.PhotoelectricCloak, weapons.ActiveGadget?.Kind);
        Assert.Equal(CloakAbilityClass, weapons.ActiveGadget?.GrantedAbility);
        double afterActivation = BeltItem(inventory, cloakId).Durability;
        Assert.Equal(StartDurability - CloakActivationFraction, afterActivation, precision: 6);

        // Next held frame drains ContinuousCost (5 / 100 = 0.05 per second).
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        Assert.True(weapons.Cloaked);
        double afterDrainTick = BeltItem(inventory, cloakId).Durability;
        Assert.Equal(afterActivation - (CloakDrainPerSecond * PawnBlackboard.TickSeconds), afterDrainTick, precision: 6);

        // Hold across remaining ticks until durability drains to zero and cloak auto-deactivates.
        for (int step = 0; step < 6; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        }

        Assert.Equal(0, BeltItem(inventory, cloakId).Durability, precision: 6);
        Assert.False(weapons.Cloaked);
        Assert.Null(weapons.ActiveGadget);

        // Attempting to reactivate while empty does nothing.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.False(weapons.Cloaked);
        Assert.Null(weapons.ActiveGadget);
    }

    [RealDataFact]
    public void Photoelectric_cloak_refuses_activation_when_durability_is_below_activation_cost()
    {
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: CloakActivationFraction - 0.01);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);

        Assert.False(weapons.Cloaked);
        Assert.Null(weapons.ActiveGadget);
        Assert.Equal(CloakActivationFraction - 0.01, BeltItem(inventory, cloakId).Durability, precision: 6);
    }

    [RealDataFact]
    public void Photoelectric_cloak_deactivates_on_release_cancel_or_fire_block()
    {
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 1.0);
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
        GadgetDefinition delayed = DefaultCloakDefinition() with
        {
            UseActivationDelay = true,
            ActivationDelaySeconds = PawnBlackboard.TickSeconds * 2.5,
        };
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 1.0, delayed);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.GadgetActivating);
        Assert.False(weapons.Cloaked);
        Assert.Equal(1.0, BeltItem(inventory, cloakId).Durability, precision: 6);

        // Releasing before delay completes cancels without charging activation cost.
        frame++;
        weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        Assert.False(weapons.GadgetActivating);
        Assert.False(weapons.Cloaked);
        Assert.Equal(1.0, BeltItem(inventory, cloakId).Durability, precision: 6);

        // Holding through the delay activates and charges ActivationCost.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.GadgetActivating);
        for (int step = 0; step < 3 && !weapons.Cloaked; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        }

        Assert.False(weapons.GadgetActivating);
        Assert.True(weapons.Cloaked);
        Assert.Equal(1.0 - CloakActivationFraction, BeltItem(inventory, cloakId).Durability, precision: 6);
    }

    [RealDataFact]
    public void Gadget_skips_static_activation_cost_when_dynamic_or_manual_consume()
    {
        GadgetDefinition dynamicCost = DefaultCloakDefinition() with { UseDynamicActivationCost = true };
        (RaidInventory invDynamic, Guid idDynamic) = CreateWithCloak(durability: 0.05, dynamicCost);
        RaidWeapons weaponsDynamic = new(invDynamic, TestGameData.Data);
        Dictionary<Guid, ulong> objectsDynamic = new() { [idDynamic] = GadgetHandle };

        uint frame = DrawItem(weaponsDynamic, objectsDynamic, 1);
        frame++;
        weaponsDynamic.Apply(Primary(frame, fireDown: true, firePressed: true), objectsDynamic);
        Assert.True(weaponsDynamic.Cloaked);
        Assert.Equal(0.05, BeltItem(invDynamic, idDynamic).Durability, precision: 6);

        GadgetDefinition manualConsume = DefaultCloakDefinition() with { ShouldAutomaticallyConsumeActivationCost = false };
        (RaidInventory invManual, Guid idManual) = CreateWithCloak(durability: 0.05, manualConsume);
        RaidWeapons weaponsManual = new(invManual, TestGameData.Data);
        Dictionary<Guid, ulong> objectsManual = new() { [idManual] = GadgetHandle };

        frame = DrawItem(weaponsManual, objectsManual, 1);
        frame++;
        weaponsManual.Apply(Primary(frame, fireDown: true, firePressed: true), objectsManual);
        Assert.True(weaponsManual.Cloaked);
        Assert.Equal(0.05, BeltItem(invManual, idManual).Durability, precision: 6);
    }

    [RealDataFact]
    public void Gadget_respects_cancel_on_stop_use_and_stop_item_when_ability_ends()
    {
        GadgetDefinition toggleLike = DefaultCloakDefinition() with
        {
            CancelAbilityOnStopUse = false,
            StopUsingItemWhenAbilityEnds = false,
        };
        const double StartDurability = CloakActivationFraction + (CloakDrainPerSecond * PawnBlackboard.TickSeconds * 1.5);
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: StartDurability, toggleLike);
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
        for (int step = 0; step < 4 && weapons.Cloaked; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        }

        Assert.False(weapons.Cloaked);
        Assert.False(weapons.GadgetUseStopped);
    }

    private static GadgetDefinition DefaultCloakDefinition() => new(
        GadgetCatalog.PhotoelectricCloakTechnicalName,
        GadgetKind.PhotoelectricCloak,
        CloakActivationFraction,
        CloakDrainPerSecond,
        SuppressesArcSight: true,
        CloakAbilityClass);

    private static (RaidInventory Inventory, Guid ItemId) CreateWithCloak(double durability, GadgetDefinition? definition = null)
    {
        ItemDefinition item = TestGameData.Data.Items.ByTechnicalName[GadgetCatalog.PhotoelectricCloakTechnicalName];
        ushort index = checked((ushort)item.UsableIndex);
        GadgetDefinition cloak = definition ?? DefaultCloakDefinition();
        RaidItems items = TestGameData.Items.WithGadgets(new Dictionary<ushort, GadgetDefinition> { [index] = cloak });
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
        for (int step = 0; step < 30; step++)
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

        return new WeaponInput(frame, flags, 0, 0);
    }
}
