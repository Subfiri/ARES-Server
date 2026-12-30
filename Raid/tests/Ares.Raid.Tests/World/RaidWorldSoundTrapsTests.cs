using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>End-to-end sound trap wiring inside <see cref="RaidWorld"/>.</summary>
public sealed class RaidWorldSoundTrapsTests
{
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

    [Fact]
    public void PutDown_ignores_owner_in_RaidWorld_and_cleans_up_on_lethal_hit()
    {
        (ScriptedPlayer session, _, double at) = PlayerShellTests.Ready();
        RaidWorld raid = session.Raid;

        Vector3D location = session.Member.Motion?.Motion.Position ?? default;
        RaidSoundTrap placed = raid.PutDownSoundTrap(session.Member, SoundTrap(), location, new Rotator(0, 90, 0), at);
        Assert.Equal(SoundTrapPhase.Idle, placed.Phase);
        Assert.Equal(session.Member.Id, placed.Owner.Id);
        Assert.Equal(WorldSoundTraps.DefaultMaxHealth, placed.Health);
        Assert.Single(raid.SoundTraps.Live);

        // Owner standing at the trap location is ignored (IgnoreSameTeam = true).
        raid.Tick(at + 1.0);
        Assert.Equal(SoundTrapPhase.Idle, raid.SoundTraps.All[placed.Index].Phase);
        Assert.Empty(raid.SoundTrapAlarms);

        // Enemy hit reduces HP; lethal hit removes the trap from Live.
        double world = raid.WorldSeconds(at + 1.0);
        long enemyId = session.Member.Id + 999;
        Assert.True(raid.SoundTraps.Hit(placed.Index, 10, enemyId, world));
        Assert.Equal(20, raid.SoundTraps.All[placed.Index].Health);

        Assert.True(raid.SoundTraps.Hit(placed.Index, 20, enemyId, world + 0.5));
        Assert.Equal(SoundTrapPhase.Removed, raid.SoundTraps.All[placed.Index].Phase);
        Assert.Empty(raid.SoundTraps.Live);
    }

    [Fact]
    public void TakeSoundTrapAlarms_returns_and_clears_pending_pulses()
    {
        (ScriptedPlayer session, _, double at) = PlayerShellTests.Ready();
        RaidWorld raid = session.Raid;

        Assert.Empty(raid.TakeSoundTrapAlarms());
        Assert.Empty(raid.SoundTrapAlarms);

        Vector3D location = session.Member.Motion?.Motion.Position ?? default;
        RaidSoundTrap placed = raid.PutDownSoundTrap(session.Member, SoundTrap(), location, new Rotator(0, 0, 0), at);
        Assert.NotNull(placed);
        raid.Tick(at + 1.0);
        Assert.Empty(raid.TakeSoundTrapAlarms());
    }

    [Fact]
    public void Sight_callback_blocks_detection_through_walls()
    {
        List<RaidSoundTrap> alarms = [];
        Vector3D trapAt = new(0, 0, 0);
        MineVisitor enemy = new(Player: 99, Centre: new Vector3D(100, 0, 0), Radius: 34, HalfHeight: 88, Speed: 0);
        WorldSoundTraps traps = new(() => [enemy], (a, b) => a == b, alarms.Add, (_, _) => false);

        RaidSoundTrap placed = traps.Place(SoundTrap(), new RoundShooter(1, 0, 0, trapAt, false), trapAt, new Rotator(0, 0, 0), 0);
        traps.Advance(1.0);
        Assert.Equal(SoundTrapPhase.Idle, traps.All[placed.Index].Phase);
        Assert.Empty(alarms);
    }
}
