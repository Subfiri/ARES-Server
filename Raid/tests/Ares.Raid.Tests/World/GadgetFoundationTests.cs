using Ares.Common.Game.Inventory;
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

/// <summary>Covers the server-side gadget foundation: Photoelectric Cloak, Binoculars, Integrated Binoculars, belt wear and ARC sight suppression.</summary>
public sealed class GadgetFoundationTests
{
    private const ulong PlayerTarget = 7;
    private const ulong GadgetHandle = 36;
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;

    [Fact]
    public void Supported_gadgets_are_registered_without_duplicating_noisemaker()
    {
        Assert.Equal(
            [
                GadgetCatalog.PhotoelectricCloakTechnicalName,
                GadgetCatalog.BinocularsTechnicalName,
                GadgetCatalog.IntegratedBinocularsTechnicalName,
            ],
            GadgetCatalog.ByTechnicalName.Keys);
        Assert.DoesNotContain(GadgetCatalog.ByTechnicalName.Keys, name => name.Contains("Noise", StringComparison.OrdinalIgnoreCase));

        foreach (string technicalName in GadgetCatalog.ByTechnicalName.Keys)
        {
            Assert.True(TestGameData.Data.Items.ByTechnicalName.TryGetValue(technicalName, out ItemDefinition? item), $"Missing {technicalName} in game data");
            ushort index = checked((ushort)item.UsableIndex);
            Assert.True(TestGameData.Items.Gadgets.ContainsKey(index), $"Gadget {technicalName} not registered in RaidItems.Gadgets");
            Assert.Equal(item.ItemClass, TestGameData.Items.HeldItemClasses[index]);
        }
    }

    [Fact]
    public void Wear_belt_item_clamps_to_zero_updates_version_and_validates_arguments()
    {
        (RaidInventory inventory, Guid cloakId) = CreateWithBeltItem(GadgetCatalog.PhotoelectricCloakTechnicalName, durability: 0.4);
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

    [Fact]
    public void Photoelectric_cloak_activates_drains_durability_suppresses_sight_and_deactivates_on_depletion()
    {
        const double StartDurability = GadgetCatalog.DefaultCloakDrainPerSecond * PawnBlackboard.TickSeconds * 3.5;
        (RaidInventory inventory, Guid cloakId) = CreateWithBeltItem(GadgetCatalog.PhotoelectricCloakTechnicalName, durability: StartDurability);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [cloakId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        Assert.False(weapons.Cloaked);
        Assert.Null(weapons.ActiveGadget);

        // Press primary fire to activate cloak (no drain on the activation frame itself).
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.True(weapons.Cloaked);
        Assert.Equal(GadgetKind.PhotoelectricCloak, weapons.ActiveGadget?.Kind);
        Assert.Equal(StartDurability, BeltItem(inventory, cloakId).Durability, precision: 6);

        // Next held frame drains durability.
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        Assert.True(weapons.Cloaked);
        double afterDrainTick = BeltItem(inventory, cloakId).Durability;
        Assert.True(afterDrainTick < StartDurability);
        Assert.True(afterDrainTick > 0);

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

    [Fact]
    public void Photoelectric_cloak_deactivates_on_release_cancel_or_fire_block()
    {
        (RaidInventory inventory, Guid cloakId) = CreateWithBeltItem(GadgetCatalog.PhotoelectricCloakTechnicalName, durability: 1.0);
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

    [Theory]
    [InlineData(GadgetCatalog.BinocularsTechnicalName, GadgetKind.Binoculars)]
    [InlineData(GadgetCatalog.IntegratedBinocularsTechnicalName, GadgetKind.IntegratedBinoculars)]
    public void Binoculars_activate_and_deactivate_without_draining_or_cloaking(string technicalName, GadgetKind expectedKind)
    {
        (RaidInventory inventory, Guid itemId) = CreateWithBeltItem(technicalName, durability: 1.0);
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Dictionary<Guid, ulong> objects = new() { [itemId] = GadgetHandle };

        uint frame = DrawItem(weapons, objects, 1);
        frame++;
        weapons.Apply(Primary(frame, fireDown: true, firePressed: true), objects);
        Assert.Equal(expectedKind, weapons.ActiveGadget?.Kind);
        Assert.False(weapons.Cloaked);

        for (int step = 0; step < 10; step++)
        {
            frame++;
            weapons.Apply(Primary(frame, fireDown: true, firePressed: false), objects);
        }

        Assert.Equal(1.0, BeltItem(inventory, itemId).Durability, precision: 6);
        Assert.Equal(expectedKind, weapons.ActiveGadget?.Kind);

        frame++;
        weapons.Apply(Primary(frame, fireDown: false, firePressed: false), objects);
        Assert.Null(weapons.ActiveGadget);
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

    private static (RaidInventory Inventory, Guid ItemId) CreateWithBeltItem(string technicalName, double durability)
    {
        ItemDefinition item = TestGameData.Data.Items.ByTechnicalName[technicalName];
        PlayerLoadout baseLoadout = InventoryTests.StandardLoadout();
        InventoryItem branch = baseLoadout.Items.Single(entry => TestGameData.Items.Definitions.StandardBranch(entry.GameAssetId) == TestGameData.Loadout.Branches.QuickUse);
        InventoryItem container = baseLoadout.Items.Single(entry => entry.InstanceId == branch.Slots[0]);
        string target = container.Slots[0];
        Guid id = Guid.NewGuid();
        InventoryItem gadget = new(id.ToString("D"), item.AssetId, 1, [], durability * 100, 100, "", "gadget", 0);
        PlayerLoadout loadout = baseLoadout with
        {
            Items = [.. baseLoadout.Items.Select(entry => entry.InstanceId == target ? entry with { Slots = [gadget.InstanceId] } : entry), gadget],
        };
        return (new RaidInventory(TestGameData.Items, loadout), id);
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
