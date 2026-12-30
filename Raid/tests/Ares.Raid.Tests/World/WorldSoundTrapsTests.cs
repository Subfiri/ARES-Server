using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Lifecycle tests for <see cref="WorldSoundTraps"/> using real extracted <c>DA_Item_Deployable_SoundTrap</c> data.</summary>
public sealed class WorldSoundTrapsTests
{
    private const long Owner = 1;
    private const long Mate = 2;
    private const long Stranger = 3;

    // Exact extracted values from Arc Raiders Paks via PR #141 DeployableTrapReader and BP_WItem_Deployable_SoundTrap_C.
    private static DeployableTrapDefinition SoundTrap() => new(
        "DA_Item_Deployable_SoundTrap",
        "/Game/Pioneer/Items/Deployables/SoundTrap/BP_Item_Deployable_SoundTrap.BP_Item_Deployable_SoundTrap_C",
        2028871781,
        "/Game/Pioneer/Items/Deployables/SoundTrap/BP_WItem_Deployable_SoundTrap.BP_WItem_Deployable_SoundTrap_C",
        HoldDuration: 1,
        Cooldown: 0.5,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: false,
        BlockSprintDuringPrimaryUse: true,
        Placement: new DeployPlacementRules(500, AlignToSurface: true, AlignWithAim: true, LevelOnly: false, MostSlope: 45, GroundTrace: 0, SurfaceOffset: 0),
        ServerTriggers: [],
        WatchRadius: 800);

    private static bool Friends(long a, long b) => a == b || (a == Owner && b == Mate);

    [Fact]
    public void Sound_trap_matches_guard_and_exposes_resolved_asset_paths()
    {
        DeployableTrapDefinition trap = SoundTrap();
        Assert.True(WorldSoundTraps.IsSoundTrap(trap));
        Assert.False(WorldSoundTraps.IsSoundTrap(trap with { WatchRadius = null }));
        Assert.False(WorldSoundTraps.IsSoundTrap(trap with { Leaves = "/Game/SomeItem.SomeItem_C" }));
        Assert.False(WorldSoundTraps.IsSoundTrap(trap with { Blast = new JumpMineBlast(new BlastArea("GETT", 100, [], true), true, [], new ArcAttackDamage(ArcDamageType.Explosive, 10)) }));

        Assert.Equal(30, WorldSoundTraps.DefaultMaxHealth);
        Assert.Equal("/Game/Pioneer/Effects/Systems/Gadgets/NS_SoundTrap_Alarmed.NS_SoundTrap_Alarmed", WorldSoundTraps.AlarmedNiagaraEffect);
        Assert.Equal("/Game/Pioneer/Effects/DataAssets/Explosions/DA_Break_SoundTrap_Small.DA_Break_SoundTrap_Small", WorldSoundTraps.DestructionDataAsset);
        Assert.Equal("/Game/Pioneer/Audio/Gadgets/JumpMine/JumpMine_Deploy.JumpMine_Deploy", WorldSoundTraps.DeploymentSound);
        Assert.Equal("/Game/Pioneer/Audio/SoundTraps/SoundTrap_RaiderClock_Alarm.SoundTrap_RaiderClock_Alarm", WorldSoundTraps.AlarmedSound);
        Assert.Equal("/Game/Pioneer/Audio/SoundTraps/SoundTrap_RaiderClock_TickingLoop.SoundTrap_RaiderClock_TickingLoop", WorldSoundTraps.IdleSound);
    }

    [Fact]
    public void Sound_trap_ignores_owner_and_squad_and_pulses_periodically_for_enemies()
    {
        List<MineVisitor> visitors = [new(Mate, new Vector3D(200, 0, 80), 40, 80, 0)];
        List<RaidSoundTrap> alarms = [];
        WorldSoundTraps traps = new(() => visitors, Friends, alarms.Add);

        RaidSoundTrap placed = traps.Place(SoundTrap(), new RoundShooter(Owner, 10, 100, default, false), default, default, world: 10);
        Assert.Equal(SoundTrapPhase.Idle, placed.Phase);
        Assert.Equal(800, placed.WatchRadius);
        Assert.Equal(1, placed.PeriodicEffectsInterval);
        Assert.True(placed.IgnoreSameTeam);
        Assert.Equal(30, placed.Health);

        // Squadmate inside WatchRadius does not trigger alarm.
        traps.Advance(11);
        Assert.Equal(SoundTrapPhase.Idle, traps.All[0].Phase);
        Assert.Empty(alarms);

        // Stranger enters WatchRadius (800 cm) -> immediate alarm, then periodic 1s pulses.
        visitors.Add(new MineVisitor(Stranger, new Vector3D(750, 0, 80), 40, 80, 0));
        traps.Advance(12);
        Assert.Single(alarms);
        Assert.Equal(SoundTrapPhase.Alarmed, traps.All[0].Phase);
        Assert.Equal(13, traps.All[0].NextPulseAt);

        traps.Advance(12.9);
        Assert.Single(alarms);

        traps.Advance(14.0);
        Assert.Equal(3, alarms.Count);

        // Stranger leaves -> returns to Idle and stops pulsing.
        visitors.RemoveAll(v => v.Player == Stranger);
        traps.Advance(15.0);
        Assert.Equal(SoundTrapPhase.Idle, traps.All[0].Phase);
        Assert.Null(traps.All[0].NextPulseAt);
        Assert.Equal(3, alarms.Count);
    }

    [Fact]
    public void Sound_trap_takes_damage_honors_ignore_same_team_and_removes_at_zero_health()
    {
        List<MineVisitor> visitors = [new(Stranger, new Vector3D(100, 0, 0), 40, 80, 0)];
        List<RaidSoundTrap> alarms = [];
        WorldSoundTraps traps = new(() => visitors, Friends, alarms.Add);

        traps.Place(SoundTrap(), new RoundShooter(Owner, 10, 100, default, false), default, default, world: 0);

        // Squadmate damage ignored when IgnoreSameTeam = true.
        Assert.False(traps.Hit(0, 10, Mate, 1));
        Assert.Equal(30, traps.All[0].Health);

        // Enemy partial hit reduces health and keeps trap active.
        Assert.True(traps.Hit(0, 18, Stranger, 2));
        Assert.Equal(12, traps.All[0].Health);
        Assert.Equal(SoundTrapPhase.Idle, traps.All[0].Phase);

        // Lethal hit removes trap cleanly and stops future alarms.
        Assert.True(traps.Hit(0, 12, Stranger, 3));
        Assert.Equal(0, traps.All[0].Health);
        Assert.Equal(SoundTrapPhase.Removed, traps.All[0].Phase);
        Assert.True(traps.All[0].Gone);
        Assert.Empty(traps.Live);
        Assert.False(traps.Hit(0, 5, Stranger, 4));

        traps.Advance(10);
        Assert.Empty(alarms);
    }

    [Fact]
    public void Sound_trap_removal_clears_live_list_and_stops_alarms()
    {
        List<MineVisitor> visitors = [new(null, new Vector3D(100, 0, 0), 40, 80, 0)];
        List<RaidSoundTrap> alarms = [];
        WorldSoundTraps traps = new(() => visitors, Friends, alarms.Add);

        traps.Place(SoundTrap(), new RoundShooter(Owner, 10, 100, default, false), default, default, world: 0);
        Assert.True(traps.Remove(0, 1));
        Assert.False(traps.Remove(0, 2));
        Assert.Equal(SoundTrapPhase.Removed, traps.All[0].Phase);
        Assert.True(traps.All[0].Gone);
        Assert.Empty(traps.Live);

        traps.Advance(10);
        Assert.Empty(alarms);
    }
}
