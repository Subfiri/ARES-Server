using Ares.Raid.World.Actors;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class WorldTimedMinesTests
{
    private static readonly Vector3D s_origin = new(0, 0, 0);
    private static readonly Rotator s_level = new(0, 0, 0);
    private static readonly RoundShooter s_owner = new(42, 1, 10, default, false);

    private static DeployableTrapDefinition TimedMineDefinition(
        string technicalName = WorldTimedMines.TechnicalName,
        JumpMineBlast? blast = null,
        bool includeBlast = true,
        params DeployableTrapTriggerStep[] triggers) =>
        new(
            technicalName,
            "/Game/Pioneer/Items/Deployables/TimedMine_Explosive/BP_Item_TimedMine_Explosive.BP_Item_TimedMine_Explosive_C",
            409593267,
            "/Game/Pioneer/Items/Deployables/TimedMine_Explosive/BP_WItem_TimedMine_Explosive.BP_WItem_TimedMine_Explosive_C",
            HoldDuration: 2,
            Cooldown: 0.5,
            ConsumedOnUse: true,
            WalkOnPrimaryUse: false,
            BlockSprintDuringPrimaryUse: true,
            Placement: new DeployPlacementRules(300, AlignToSurface: true, AlignWithAim: false, LevelOnly: false, MostSlope: 45, GroundTrace: 300, SurfaceOffset: 0),
            ServerTriggers: [.. triggers],
            WatchRadius: null,
            MaxHealth: null,
            FriendlyFire: null,
            Blast: includeBlast
                ? blast ?? new JumpMineBlast(
                    new BlastArea(
                        "/Game/Pioneer/Items/Deployables/TimedMine_Explosive/GETT_TimedMine_Explosive.GETT_TimedMine_Explosive_C",
                        1500,
                        [
                            new FloatCurveKey(0.3f, 1f, CurveInterpolation.Cubic, 0f, 0f),
                            new FloatCurveKey(1f, 0f, CurveInterpolation.Cubic, 0f, 0f),
                        ],
                        Occluded: true),
                    HurtsOwner: true,
                    Effects: [],
                    Damage: new ArcAttackDamage(ArcDamageType.Explosive, 1000))
                : null,
            Push: new JumpMinePush(ForceMagnitude.VeryHeavy, ForceMagnitude.VeryHeavy, Weakens: true),
            Leaves: null);

    [Fact]
    public void IsTimedMine_accepts_verified_timed_mine_and_rejects_others()
    {
        Assert.True(WorldTimedMines.IsTimedMine(TimedMineDefinition()));
        Assert.False(WorldTimedMines.IsTimedMine(TimedMineDefinition(technicalName: "DA_Item_WhiteFlag")));
        Assert.False(WorldTimedMines.IsTimedMine(TimedMineDefinition(includeBlast: false)));
        Assert.False(WorldTimedMines.IsTimedMine(TimedMineDefinition(triggers: new DeployableTrapTriggerStep("OnArmed_Server", "Start", 1))));
    }

    [Fact]
    public void Placed_mine_uses_verified_default_fuse_of_7_7_seconds()
    {
        List<RaidTimedMine> burst = [];
        WorldTimedMines mines = new(burst.Add);
        RaidTimedMine placed = mines.Place(TimedMineDefinition(), s_owner, s_origin, s_level, now: 10);

        Assert.Equal(WorldTimedMines.DefaultFuseSeconds, placed.FuseSeconds);
        Assert.Equal(7.7, placed.FuseSeconds);
        Assert.Equal(17.7, placed.DetonatesAt);

        mines.Step(17.6);
        Assert.Empty(burst);

        mines.Step(17.7);
        RaidTimedMine detonated = Assert.Single(burst);
        Assert.Equal(17.7, detonated.Since);
        Assert.Empty(mines.Live);
    }

    [Fact]
    public void Placed_mine_without_fuse_stays_standing_until_detonated()
    {
        List<RaidTimedMine> burst = [];
        WorldTimedMines mines = new(burst.Add);
        RaidTimedMine placed = mines.Place(TimedMineDefinition(), s_owner, new Vector3D(10, 20, 30), s_level, now: 5, fuseSeconds: null);

        Assert.Null(placed.FuseSeconds);
        Assert.Null(placed.DetonatesAt);
        Assert.True(placed.Stands);
        Assert.False(placed.Gone);
        Assert.Equal([0], mines.Live);

        mines.Step(1000);
        Assert.Empty(burst);
        Assert.Equal(TimedMinePhase.Placed, mines.All[0].Phase);

        Assert.True(mines.Detonate(placed.Index, now: 12));
        Assert.False(mines.Detonate(placed.Index, now: 13));
        Assert.Empty(mines.Live);
        Assert.Equal(TimedMinePhase.Detonated, mines.All[0].Phase);
        Assert.True(mines.All[0].Gone);
        Assert.Equal(12, mines.All[0].Since);
        Assert.Single(burst);

        JumpMineBurst effect = Assert.Single(burst).BurstEffect;
        Assert.Equal(1500, effect.Blast!.Area.Radius);
        Assert.True(effect.Blast.Area.Occluded);
        Assert.True(effect.Blast.HurtsOwner);
        Assert.Equal(1000, effect.Blast.Damage!.Amount);
        Assert.Equal(ForceMagnitude.VeryHeavy, effect.Push!.Force);
        Assert.Equal(ForceMagnitude.VeryHeavy, effect.Push.Reach);
        Assert.True(effect.Push.Weakens);
    }

    [Fact]
    public void Placed_mine_with_explicit_fuse_detonates_when_due()
    {
        List<RaidTimedMine> burst = [];
        WorldTimedMines mines = new(burst.Add);
        RaidTimedMine placed = mines.Place(TimedMineDefinition(), s_owner, s_origin, s_level, now: 10, fuseSeconds: 3.5);

        Assert.Equal(13.5, placed.DetonatesAt);

        mines.Step(13.4);
        Assert.Empty(burst);

        mines.Step(13.5);
        RaidTimedMine mine = Assert.Single(burst);
        Assert.Equal(13.5, mine.Since);
        Assert.Empty(mines.Live);
    }

    [Fact]
    public void Remove_ends_mine_without_bursting()
    {
        List<RaidTimedMine> burst = [];
        WorldTimedMines mines = new(burst.Add);
        RaidTimedMine placed = mines.Place(TimedMineDefinition(), s_owner, s_origin, s_level, now: 1, fuseSeconds: 2);

        Assert.True(mines.Remove(placed.Index, now: 1.5));
        Assert.False(mines.Remove(placed.Index, now: 2));
        Assert.False(mines.Detonate(placed.Index, now: 3));
        mines.Step(10);

        Assert.Empty(burst);
        Assert.Empty(mines.Live);
        Assert.Equal(TimedMinePhase.Removed, mines.All[0].Phase);
        Assert.Equal(1.5, mines.All[0].Since);
    }

    [Fact]
    public void Rejects_invalid_definitions_fuse_and_indices()
    {
        WorldTimedMines mines = new(_ => { });

        Assert.Throws<ArgumentException>(() => mines.Place(TimedMineDefinition(technicalName: "DA_Item_DoorBlocker"), s_owner, s_origin, s_level, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => mines.Place(TimedMineDefinition(), s_owner, s_origin, s_level, 0, fuseSeconds: -0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => mines.Place(TimedMineDefinition(), s_owner, s_origin, s_level, 0, fuseSeconds: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => mines.Detonate(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => mines.Remove(0, 1));
    }
}
