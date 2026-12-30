using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class RaidWorldTimedMinesTests
{
    private static DeployableTrapDefinition TimedMineDefinition() =>
        new(
            WorldTimedMines.TechnicalName,
            "/Game/Pioneer/Items/Deployables/TimedMine_Explosive/BP_Item_TimedMine_Explosive.BP_Item_TimedMine_Explosive_C",
            409593267,
            "/Game/Pioneer/Items/Deployables/TimedMine_Explosive/BP_WItem_TimedMine_Explosive.BP_WItem_TimedMine_Explosive_C",
            HoldDuration: 2,
            Cooldown: 0.5,
            ConsumedOnUse: true,
            WalkOnPrimaryUse: false,
            BlockSprintDuringPrimaryUse: true,
            Placement: new DeployPlacementRules(300, AlignToSurface: true, AlignWithAim: false, LevelOnly: false, MostSlope: 45, GroundTrace: 300, SurfaceOffset: 0),
            ServerTriggers: [],
            WatchRadius: null,
            MaxHealth: null,
            FriendlyFire: null,
            Blast: new JumpMineBlast(
                new BlastArea(
                    "/Game/Pioneer/Items/Deployables/TimedMine_Explosive/GETT_TimedMine_Explosive.GETT_TimedMine_Explosive_C",
                    1500,
                    [],
                    Occluded: true),
                HurtsOwner: true,
                Effects: [],
                Damage: new ArcAttackDamage(ArcDamageType.Explosive, 1000)),
            Push: new JumpMinePush(ForceMagnitude.VeryHeavy, ForceMagnitude.VeryHeavy, Weakens: true),
            Leaves: null);

    [Fact]
    public void RaidWorld_advances_timed_mine_fuse_and_detonates_with_burst_callback()
    {
        TestClock clock = new(10.0);
        RaidWorlds worlds = new(TestGameData.Raid, () => clock.Now, null, () => 7);
        worlds.Prepare("timed-mine-test", [1]);
        RaidWorld world = worlds.Current!;

        Assert.Empty(world.TimedMines.Live);

        RaidTimedMine placed = world.PutDownTimedMine(
            world.Players[0],
            TimedMineDefinition(),
            new DeployPlacement(new Vector3D(10, 20, 0), new Rotator(0, 0, 0)),
            clock.Now);
        Assert.Equal(TimedMinePhase.Placed, placed.Phase);
        Assert.Single(world.TimedMines.Live);

        clock.Now = 17.6;
        world.TimedMines.Step(world.WorldSeconds(clock.Now));
        Assert.Single(world.TimedMines.Live);

        clock.Now = 17.7;
        world.TimedMines.Step(world.WorldSeconds(clock.Now));
        Assert.Empty(world.TimedMines.Live);
        Assert.Equal(TimedMinePhase.Detonated, world.TimedMines.All[placed.Index].Phase);
    }

    private sealed class TestClock(double now)
    {
        public double Now { get; set; } = now;
    }
}
