using System.Collections.Immutable;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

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

    /// <summary>The game data of the Dam before anything is built from it, for tests that change a table.</summary>
    internal static GameDataContent BaseContent => s_content.Value;

    private static GameDataContent ReadBaseContent()
    {
        System.Reflection.MethodInfo read = typeof(GameDataSet).Assembly
            .GetType("Ares.Common.GameData.GameDataReader", throwOnError: true)!
            .GetMethod("Read", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!;
        return (GameDataContent)read.Invoke(null, [GameDataDirectory.Open(TestGameData.Data.Source!), MapSelection.Only(GameNames.Maps.Dam)])!;
    }

    [Fact]
    public void Supported_gadgets_include_photoelectric_cloak_and_binoculars()
    {
        Assert.Equal(
            [
                GadgetCatalog.PhotoelectricCloakTechnicalName,
                GadgetCatalog.CommonBinocularsTechnicalName,
                GadgetCatalog.IntegratedBinocularsTechnicalName,
            ],
            GadgetCatalog.KindsByTechnicalName.Keys);
        Assert.Equal(GadgetKind.PhotoelectricCloak, GadgetCatalog.KindsByTechnicalName[GadgetCatalog.PhotoelectricCloakTechnicalName]);
        Assert.Equal(GadgetKind.CommonBinoculars, GadgetCatalog.KindsByTechnicalName[GadgetCatalog.CommonBinocularsTechnicalName]);
        Assert.Equal(GadgetKind.IntegratedBinoculars, GadgetCatalog.KindsByTechnicalName[GadgetCatalog.IntegratedBinocularsTechnicalName]);
        Assert.DoesNotContain(GadgetCatalog.KindsByTechnicalName.Keys, name => name.Contains("Noise", StringComparison.OrdinalIgnoreCase));
    }

    [RealDataTheory]
    [InlineData(GadgetCatalog.CommonBinocularsTechnicalName, GadgetKind.CommonBinoculars, 0, 10)]
    [InlineData(GadgetCatalog.IntegratedBinocularsTechnicalName, GadgetKind.IntegratedBinoculars, 0, 10)]
    public void Binoculars_register_from_extracted_game_data_without_arc_sight_suppression(
        string technicalName,
        GadgetKind expectedKind,
        double expectedActivationCost,
        double expectedContinuousCost)
    {
        Assert.True(TestGameData.Data.Items.ByTechnicalName.TryGetValue(technicalName, out ItemDefinition? item));
        ushort index = checked((ushort)item.UsableIndex);
        if (TestGameData.Data.Items.GadgetItemsByTechnicalName.TryGetValue(technicalName, out GadgetItemDefinition? extracted))
        {
            GadgetDefinition definition = Assert.Contains(index, TestGameData.Items.Gadgets);
            Assert.Equal(expectedKind, definition.Kind);
            Assert.Equal(expectedActivationCost, definition.ActivationCost, precision: 6);
            Assert.Equal(expectedContinuousCost, definition.DrainPerSecond, precision: 6);
            Assert.Equal(extracted.ActivationCost, definition.ActivationCost, precision: 6);
            Assert.Equal(extracted.ContinuousCost, definition.DrainPerSecond, precision: 6);
            Assert.Equal(extracted.GrantedAbility, definition.GrantedAbility);
            Assert.False(definition.SuppressesArcSight);
        }
        else
        {
            Assert.DoesNotContain(index, TestGameData.Items.Gadgets.Keys);
        }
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
    public void Photoelectric_cloak_switches_on_with_exactly_its_activation_cost_and_runs_on_what_recharges_meanwhile()
    {
        GadgetItemDefinition costly = DefaultCloakItem() with { ActivationCost = SnapHookParameters.PowerMaximum, CancelAbilityOnStopUse = true };
        (RaidInventory inventory, Guid cloakId) = CreateWithCloak(durability: 1.0, costly);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);
        Assert.Equal(0, weapons.GadgetPower, precision: 6);

        // Power recharges until the activation delay is over, and the drain takes that again.
        while (weapons.GadgetActivating)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        }

        Assert.True(weapons.Cloaked);
        Assert.True(weapons.GadgetPower > 0);
        for (int step = 0; step < 60 && weapons.Cloaked; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        }

        Assert.False(weapons.Cloaked);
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

    [RealDataTheory]
    [InlineData(GadgetCatalog.CommonBinocularsTechnicalName)]
    [InlineData(GadgetCatalog.IntegratedBinocularsTechnicalName)]
    public void Binoculars_use_power_only_while_aiming_with_the_button_held(string technicalName)
    {
        (RaidInventory inventory, Guid id) = CreateWithGadget(technicalName, durability: 1.0);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [id] = GadgetHandle };
        uint frame = DrawItem(weapons, objects, 1);

        // The button alone does nothing.
        Assert.False(Step(fire: true, pressed: true, aim: false));
        Assert.False(Step(fire: false, pressed: false, aim: true));

        // Letting go of the button ends it, and so does no longer aiming.
        Assert.True(Step(fire: true, pressed: true, aim: true));
        for (int held = 0; held < 60; held++)
        {
            Assert.True(Step(fire: true, pressed: false, aim: true));
        }

        Assert.True(weapons.GadgetPower < SnapHookParameters.PowerMaximum);
        Assert.False(Step(fire: false, pressed: false, aim: true));
        Assert.True(Step(fire: true, pressed: true, aim: true));
        Assert.False(Step(fire: true, pressed: false, aim: false));
        return;

        bool Step(bool fire, bool pressed, bool aim)
        {
            WeaponInput input = Primary(++frame, fire, pressed);
            weapons.Apply(aim ? input with { Flags = input.Flags | (1UL << WeaponProtocol.SecondaryDownBit) } : input, objects);
            return weapons.ActiveGadget is not null;
        }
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

    private static (RaidInventory Inventory, Guid ItemId) CreateWithCloak(double durability, GadgetItemDefinition? overrideDefinition = null) =>
        CreateWithGadget(GadgetCatalog.PhotoelectricCloakTechnicalName, durability, overrideDefinition);

    private static (RaidInventory Inventory, Guid ItemId) CreateWithGadget(string technicalName, double durability, GadgetItemDefinition? overrideDefinition = null)
    {
        ItemDefinition item = TestGameData.Data.Items.ByTechnicalName[technicalName];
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
                .. content.GadgetItems.Where(entry => entry.TechnicalName != technicalName),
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

    [RealDataFact]
    public void Turning_the_cloak_on_and_off_in_a_raid_reaches_its_raider_and_the_others()
    {
        long asset = TestGameData.Data.Items.ByTechnicalName[GadgetCatalog.PhotoelectricCloakTechnicalName].AssetId;
        ScriptedPlayer watcher = new();
        ScriptedPlayer cloaked = new(watcher, 43, GadgetTests.AddGadget(WeaponTests.WithWeapons() with { UserId = 43 }, asset, 0));
        watcher.Possess();
        cloaked.Possess();
        (uint watching, double at) = watcher.Settle(30, 101);
        (uint frame, at) = cloaked.Settle(30, at);

        RaidInventory inventory = cloaked.Member.Inventory;
        cloaked.Equip(frame + 1, cloaked.Player.HeldItems[inventory.Containers[inventory.Belt].Items[0]!.Id], 1);
        Run(60, Allowed);
        watcher.Sent.Clear();
        cloaked.Sent.Clear();

        // Off and on again: every change builds on the list the client has by then.
        for (int use = 0; use < 2; use++)
        {
            Run(1, Allowed | (1UL << WeaponProtocol.FireDownBit) | (1UL << WeaponProtocol.FirePressedBit));
            Run(20, Allowed | (1UL << WeaponProtocol.FireDownBit));
            Assert.True(cloaked.Member.Weapons.Cloaked);
            Run(20, Allowed);
            Assert.False(cloaked.Member.Weapons.Cloaked);
        }

        // The raider's own list starts with the abilities every raider has, the one others see starts empty.
        AssertShown(cloaked, ActivatableAbilities.InitialKey, DefaultAbilities.Raider.Count + 1);
        AssertShown(watcher, 0, 1);
        return;

        void Run(int frames, ulong flags)
        {
            for (int step = 0; step < frames; step++)
            {
                cloaked.Input(frame, ++frame, position: cloaked.Member.Spawn.Location, weaponFlags: flags);
                watcher.Input(watching, ++watching, position: watcher.Member.Spawn.Location);
                cloaked.Service(at += 0.05);
                watcher.Service(at);
            }
        }

        void AssertShown(ScriptedPlayer client, int key, int id)
        {
            List<(int Key, int Base, int Removed, int Changed, int Id)> changes = [.. client.Sent
                .Where(bunch => bunch is { Opened: false, PackageExports: false, PayloadBits: > 2 } && bunch.Channel != ChannelLayout.Controller && (bunch.Payload[0] & 2) == 0)
                .Select(Change).OfType<(int, int, int, int, int)>()];
            Assert.Equal(
            [
                (key + 1, key == 0 ? -1 : key, 0, 1, id),
                (key + 2, key + 1, 1, 0, id),
                (key + 3, key + 2, 0, 1, id + 1),
                (key + 4, key + 3, 1, 0, id + 1),
            ], changes);
        }

        // The ability list's change in a bunch, or null when it is about something else.
        (int Key, int Base, int Removed, int Changed, int Id)? Change(ChannelBunch bunch)
        {
            BitReader header = new(bunch.Payload, bunch.PayloadBits);
            header.ReadBits(2);
            if (NetGuid.Read(header) != cloaked.Player.AbilitySystem)
            {
                return null;
            }

            ActorContentBlock content = StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Content;
            NetFieldTable fields = GameReplication.Catalog.FieldTable(CharacterDefaults.AbilitySystem.Class);
            ActorFieldPayload field = ActorFieldPayload.Read(new BitReader(content.Payload, content.PayloadBits), fields.Count);
            if (content.HasRepLayout || field.Index != fields.Field(PropertyNames.ActivatableAbilities).Index)
            {
                return null;
            }

            BitReader change = new(field.Payload, field.PayloadBits);
            Assert.False(change.ReadBit());
            int key = (int)change.ReadBits(32);
            int from = (int)change.ReadBits(32);
            Assert.False(change.ReadBit());
            return (key, from, (int)change.ReadBits(32), (int)change.ReadBits(32), (int)change.ReadBits(32));
        }
    }

    [Fact]
    public void Activatable_abilities_delta_writes_added_and_removed_headers_and_rejects_empty_lists()
    {
        BitWriter added = new();
        ActivatableAbilities.WriteAdded(added, arrayKey: 2, baseKey: 1, [new GrantedAbility(7, 7, 0x190003)]);
        BitReader addedReader = new(added.ToArray(), added.Length);
        Assert.False(addedReader.ReadBit()); // deltaStruct = false
        Assert.Equal(2, (int)addedReader.ReadBits(32)); // ArrayKey
        Assert.Equal(1, (int)addedReader.ReadBits(32)); // BaseKey
        Assert.False(addedReader.ReadBit()); // extra game header bit
        Assert.Equal(0, (int)addedReader.ReadBits(32)); // Removed
        Assert.Equal(1, (int)addedReader.ReadBits(32)); // Changed
        Assert.Equal(7, (int)addedReader.ReadBits(32)); // ReplicationId
        Assert.Equal(7, (int)addedReader.ReadBits(32)); // Handle
        Assert.Equal(0x190003UL, NetGuid.Read(addedReader)); // Ability class default guid

        BitWriter removed = new();
        ActivatableAbilities.WriteRemoved(removed, arrayKey: 3, baseKey: 2, [7]);
        BitReader removedReader = new(removed.ToArray(), removed.Length);
        Assert.False(removedReader.ReadBit()); // deltaStruct = false
        Assert.Equal(3, (int)removedReader.ReadBits(32)); // ArrayKey
        Assert.Equal(2, (int)removedReader.ReadBits(32)); // BaseKey
        Assert.False(removedReader.ReadBit()); // extra game header bit
        Assert.Equal(1, (int)removedReader.ReadBits(32)); // Removed
        Assert.Equal(0, (int)removedReader.ReadBits(32)); // Changed
        Assert.Equal(7, (int)removedReader.ReadBits(32)); // ReplicationId

        Assert.Throws<InvalidPacketException>(() => ActivatableAbilities.WriteAdded(new BitWriter(), 2, 1, []));
        Assert.Throws<InvalidPacketException>(() => ActivatableAbilities.WriteRemoved(new BitWriter(), 3, 2, []));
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

    [Fact]
    public void Synthetic_gadget_power_consumes_down_to_zero_pauses_recharge_and_recharges_when_released()
    {
        GameDataSet synthetic = new SyntheticGameData().Build();
        SnapHookPower power = new(synthetic);

        Assert.Equal(SnapHookParameters.PowerMaximum, power.Power, precision: 6);
        Assert.Equal((ulong)QuickItemProtocol.GadgetPowerMaximum, power.FieldValue(0));
        Assert.False(power.Consume(0, 1));
        Assert.False(power.Consume(-5, 1));

        // Activation drain lowers power and pauseRecharge holds it steady across frames.
        Assert.True(power.Consume(CloakActivationCost, 2));
        Assert.Equal(SnapHookParameters.PowerMaximum - CloakActivationCost, power.Power, precision: 6);

        WeaponInput idle = Primary(frame: 3, fireDown: false, firePressed: false);
        power.Update(idle, frame: 3, itemInHand: true, hookReady: false, pauseRecharge: true);
        Assert.Equal(SnapHookParameters.PowerMaximum - CloakActivationCost, power.Power, precision: 6);

        // Releasing pauseRecharge restores power monotonically up to maximum.
        double beforeRecharge = power.Power;
        for (uint frame = 4; frame < 4 + 30; frame++)
        {
            power.Update(Primary(frame, fireDown: false, firePressed: false), frame, itemInHand: true, hookReady: false, pauseRecharge: false);
        }

        Assert.True(power.Power > beforeRecharge);

        // Draining more than remaining clamps cleanly at 0.
        Assert.True(power.Consume(SnapHookParameters.PowerMaximum * 2, 40));
        Assert.Equal(0, power.Power, precision: 6);
        Assert.False(power.Consume(1, 41));
        Assert.Equal(0UL, power.FieldValue(41));
    }

    [Fact]
    public void Synthetic_gadget_definition_preserves_defaults_for_cloak_and_binoculars()
    {
        GadgetDefinition cloak = new(
            GadgetCatalog.PhotoelectricCloakTechnicalName,
            GadgetKind.PhotoelectricCloak,
            ActivationCost: CloakActivationCost,
            DrainPerSecond: CloakContinuousCost,
            SuppressesArcSight: true,
            GrantedAbility: "/Game/Abilities/GA_Cloak.GA_Cloak_C",
            CancelAbilityOnStopUse: true);
        GadgetDefinition binoculars = new(
            GadgetCatalog.CommonBinocularsTechnicalName,
            GadgetKind.CommonBinoculars,
            ActivationCost: 0,
            DrainPerSecond: 10,
            SuppressesArcSight: false);

        Assert.True(cloak.SuppressesArcSight);
        Assert.Equal(GadgetItemDefaults.ActivationDelay, cloak.ActivationDelaySeconds, precision: 6);
        Assert.True(cloak.CancelAbilityOnStopUse);
        Assert.True(cloak.StopUsingItemWhenAbilityEnds);
        Assert.False(binoculars.SuppressesArcSight);
        Assert.Equal(0, binoculars.ActivationCost, precision: 6);
        Assert.Equal(10, binoculars.DrainPerSecond, precision: 6);

        Guid itemId = Guid.NewGuid();
        ActiveGadgetState active = new(itemId, Asset: 12, GadgetKind.PhotoelectricCloak, StartedAtFrame: 10, Active: true, cloak.GrantedAbility);
        Assert.Equal(itemId, active.Item);
        Assert.Equal((ushort)12, active.Asset);
        Assert.True(active.Active);
        Assert.Equal(cloak.GrantedAbility, active.GrantedAbility);
    }
}
