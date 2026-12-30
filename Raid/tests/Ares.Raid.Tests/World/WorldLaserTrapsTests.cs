using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

public sealed class WorldLaserTrapsTests
{
    private const double DestroyDelay = 0.20000000298023224;

    private static readonly DeployableTrapTriggerStep[] s_laserTriggers =
    [
        new(WorldLaserTraps.OnArmedServer, "Manual", 0),
        new(WorldLaserTraps.OnTriggeredServer, "Manual", 0),
        new(WorldLaserTraps.OnDestroyServer, "Manual", DestroyDelay),
        new(WorldLaserTraps.OnHealthDepletedArmed, "GameplayTag", 0),
        new(WorldLaserTraps.OnHealthDepletedDisarmed, "GameplayTag", 0),
        new(WorldLaserTraps.OnManualTriggerServer, "Manual", 0),
        new(WorldLaserTraps.OnDisarmed, "Manual", 0),
    ];

    private static readonly DeployPlacementRules s_placement = new(500, true, true, false);

    private static readonly RoundShooter s_owner = new(100, 1, 10, default, false);

    private static DeployableTrapDefinition LaserTrap(string technicalName, long assetId, string leaves, bool friendlyFire = true) =>
        new(
            technicalName,
            $"/Game/Pioneer/Items/Deployables/{technicalName}/BP_Item_{technicalName}.BP_Item_{technicalName}_C",
            assetId,
            $"/Game/Pioneer/Items/Deployables/{technicalName}/BP_WItem_{technicalName}.BP_WItem_{technicalName}_C",
            1,
            0.5,
            true,
            false,
            true,
            s_placement,
            s_laserTriggers,
            MaxHealth: 5,
            FriendlyFire: friendlyFire,
            Leaves: leaves);

    [Theory]
    [InlineData("DA_Item_LaserTrap_DoTGrenade", -1996442482L, "/Game/Pioneer/Items/Throwable/DoTGrenade/BP_WItem_IncendiaryGrenade.BP_WItem_IncendiaryGrenade_C")]
    [InlineData("DA_Item_LaserTrap_SmokeGrenade", 1117674957L, "/Game/Pioneer/Items/Throwable/SmokeGrenade/BP_WItem_SmokeGrenade_NEW.BP_WItem_SmokeGrenade_NEW_C")]
    [InlineData("DA_Item_LaserTrap_StaminaDoT", -871523219L, "/Game/Pioneer/Items/Throwable/StaminaDoTGrenade/BP_WItem_Throwable_StaminaDoTGrenade.BP_WItem_Throwable_StaminaDoTGrenade_C")]
    [InlineData("DA_Item_LaserTrap_ThrowableDecoy", 305351814L, "/Game/Pioneer/Items/Throwable/ThrowableDecoy/BP_WItem_ThrowableDecoy.BP_WItem_ThrowableDecoy_C")]
    public void Trigger_spawns_leaves_after_destroy_delay(string name, long assetId, string leaves)
    {
        List<RaidLaserTrap> spawned = [];
        WorldLaserTraps traps = new((_, _) => false, spawned.Add);
        DeployableTrapDefinition def = LaserTrap(name, assetId, leaves);

        Assert.True(WorldLaserTraps.IsLaserTrap(def));
        RaidLaserTrap placed = traps.Place(def, s_owner, new Vector3D(10, 20, 30), new Rotator(0, 90, 0), 1.0);
        Assert.Equal(LaserTrapPhase.Placed, placed.Phase);
        Assert.Equal(5, placed.Health);
        Assert.Equal(DestroyDelay, placed.DestroyDelay);
        Assert.False(traps.Trigger(placed.Index, 1.1));

        Assert.True(traps.Arm(placed.Index, 2.0));
        Assert.Equal(LaserTrapPhase.Armed, traps.All[placed.Index].Phase);
        Assert.True(traps.Trigger(placed.Index, 3.0));
        Assert.Equal(LaserTrapPhase.Triggered, traps.All[placed.Index].Phase);

        traps.Advance(3.0 + DestroyDelay - 0.01);
        Assert.Empty(spawned);

        traps.Advance(3.0 + DestroyDelay);
        RaidLaserTrap spent = Assert.Single(spawned);
        Assert.Equal(leaves, spent.Trap.Leaves);
        Assert.Equal(LaserTrapPhase.Spent, traps.All[placed.Index].Phase);
        Assert.Empty(traps.Live);
    }

    [Fact]
    public void Disarm_prevents_spawn_when_destroyed()
    {
        List<RaidLaserTrap> spawned = [];
        WorldLaserTraps traps = new((_, _) => false, spawned.Add);
        DeployableTrapDefinition def = LaserTrap("DA_Item_LaserTrap_SmokeGrenade", 1117674957L, "/Game/Pioneer/Items/Throwable/SmokeGrenade/BP_WItem_SmokeGrenade_NEW.BP_WItem_SmokeGrenade_NEW_C");

        RaidLaserTrap placed = traps.Place(def, s_owner, default, default, 0.0);
        Assert.False(traps.Disarm(placed.Index, 0.1));
        Assert.True(traps.Arm(placed.Index, 0.2));
        Assert.True(traps.Disarm(placed.Index, 0.3));
        Assert.False(traps.ManualTrigger(placed.Index, 0.4));

        Assert.True(traps.Hit(placed.Index, 5, 200, 0.5));
        Assert.Equal(LaserTrapPhase.Removed, traps.All[placed.Index].Phase);
        traps.Advance(5.0);
        Assert.Empty(spawned);
        Assert.Empty(traps.Live);
    }

    [Fact]
    public void Lethal_hit_while_armed_triggers_and_spawns()
    {
        List<RaidLaserTrap> spawned = [];
        WorldLaserTraps traps = new((a, b) => a == 100 && b == 101, spawned.Add);
        DeployableTrapDefinition def = LaserTrap("DA_Item_LaserTrap_DoTGrenade", -1996442482L, "/Game/Pioneer/Items/Throwable/DoTGrenade/BP_WItem_IncendiaryGrenade.BP_WItem_IncendiaryGrenade_C");

        RaidLaserTrap placed = traps.Place(def, s_owner, default, default, 0.0);
        Assert.True(traps.Arm(placed.Index, 1.0));
        // FriendlyFire is true on extracted laser traps, so squadmate 101 can damage it.
        Assert.True(traps.Hit(placed.Index, 2, 101, 1.5));
        Assert.Equal(3, traps.All[placed.Index].Health);
        Assert.Equal(LaserTrapPhase.Armed, traps.All[placed.Index].Phase);

        Assert.True(traps.Hit(placed.Index, 3, 200, 2.0));
        Assert.Equal(LaserTrapPhase.Triggered, traps.All[placed.Index].Phase);

        traps.Advance(2.0 + DestroyDelay);
        Assert.Single(spawned);
    }

    [Fact]
    public void Friendly_fire_disabled_blocks_squadmate_damage()
    {
        List<RaidLaserTrap> spawned = [];
        WorldLaserTraps traps = new((a, b) => a == 100 && b == 101, spawned.Add);
        DeployableTrapDefinition def = LaserTrap("DA_Item_LaserTrap_DoTGrenade", -1996442482L, "/Game/Pioneer/Items/Throwable/DoTGrenade/BP_WItem_IncendiaryGrenade.BP_WItem_IncendiaryGrenade_C", friendlyFire: false);

        RaidLaserTrap placed = traps.Place(def, s_owner, default, default, 0.0);
        Assert.True(traps.Arm(placed.Index, 1.0));
        Assert.False(traps.Hit(placed.Index, 5, 101, 1.5));
        Assert.Equal(5, traps.All[placed.Index].Health);
        Assert.True(traps.Hit(placed.Index, 5, 100, 2.0));
        Assert.Equal(LaserTrapPhase.Triggered, traps.All[placed.Index].Phase);
    }

    [Fact]
    public void Rejects_non_laser_trap()
    {
        DeployableTrapDefinition soundTrap = new(
            "DA_Item_Deployable_SoundTrap",
            "/Game/Pioneer/Items/Deployables/SoundTrap/BP_Item_Deployable_SoundTrap.BP_Item_Deployable_SoundTrap_C",
            2028871781L,
            "/Game/Pioneer/Items/Deployables/SoundTrap/BP_WItem_Deployable_SoundTrap.BP_WItem_Deployable_SoundTrap_C",
            1,
            0.5,
            true,
            false,
            true,
            s_placement,
            [],
            WatchRadius: 800);

        Assert.False(WorldLaserTraps.IsLaserTrap(soundTrap));
        WorldLaserTraps traps = new((_, _) => false, _ => { });
        Assert.Throws<ArgumentException>(() => traps.Place(soundTrap, s_owner, default, default, 0.0));
    }

    [Fact]
    public void Blocked_beam_does_not_false_trigger_until_unoccluded()
    {
        bool[] occluded = [true];
        List<RaidLaserTrap> spawned = [];
        WorldLaserTraps traps = new((_, _) => false, spawned.Add, (_, _) => !occluded[0]);
        DeployableTrapDefinition def = LaserTrap("DA_Item_LaserTrap_DoTGrenade", -1996442482L, "/Game/Pioneer/Items/Throwable/DoTGrenade/BP_WItem_IncendiaryGrenade.BP_WItem_IncendiaryGrenade_C");

        RaidLaserTrap placed = traps.Place(def, s_owner, new Vector3D(0, 0, 50), default, 0.0);
        Assert.True(traps.Arm(placed.Index, 1.0));

        // Occluded by deployable barricade or closed moving door: must not false-trigger.
        Vector3D target = new(300, 0, 50);
        Assert.False(traps.IsBeamClear(placed.Index, target));
        Assert.False(traps.TriggerIfClear(placed.Index, target, 1.5));
        Assert.Equal(LaserTrapPhase.Armed, traps.All[placed.Index].Phase);
        traps.Advance(5.0);
        Assert.Empty(spawned);

        // Once the barricade is removed or the moving door opens, the clear beam triggers normally.
        occluded[0] = false;
        Assert.True(traps.IsBeamClear(placed.Index, target));
        Assert.True(traps.TriggerIfClear(placed.Index, target, 5.5));
        Assert.Equal(LaserTrapPhase.Triggered, traps.All[placed.Index].Phase);
        traps.Advance(5.5 + DestroyDelay);
        Assert.Single(spawned);
    }

    [Fact]
    public void Without_occlusion_callback_beam_is_clear_and_unarmed_trap_never_triggers()
    {
        WorldLaserTraps traps = new((_, _) => false, _ => { });
        DeployableTrapDefinition def = LaserTrap("DA_Item_LaserTrap_SmokeGrenade", 1117674957L, "/Game/Pioneer/Items/Throwable/SmokeGrenade/BP_WItem_SmokeGrenade_NEW.BP_WItem_SmokeGrenade_NEW_C");

        RaidLaserTrap placed = traps.Place(def, s_owner, default, default, 0.0);
        Vector3D target = new(200, 0, 0);
        Assert.True(traps.IsBeamClear(placed.Index, target));
        Assert.False(traps.TriggerIfClear(placed.Index, target, 0.5));
        Assert.Equal(LaserTrapPhase.Placed, traps.All[placed.Index].Phase);
    }
}
