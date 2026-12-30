using System.Runtime.CompilerServices;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory.Handling;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;
using static Ares.Raid.Tests.World.HandlingRig;

namespace Ares.Raid.Tests.World;

public sealed class FlareTimedMineAndRecoilEdgeTests
{
    private static readonly Vector3D s_origin = new(0, 0, 0);
    private static readonly Rotator s_level = new(0, 0, 0);
    private static readonly RoundShooter s_owner = new(42, 1, 10, default, false);
    private static readonly Guid s_gun = Guid.NewGuid();

    private static WorldFlares CreateFlares()
    {
        ReplicationContext replication = (ReplicationContext)RuntimeHelpers.GetUninitializedObject(typeof(ReplicationContext));
        WorldState state = (WorldState)RuntimeHelpers.GetUninitializedObject(typeof(WorldState));
        DownedFlareFlight flight = new(
            LifetimeSeconds: 10,
            UpdatesPerSecond: 10,
            SampleSeconds: 1,
            VerticalSpeeds: [200, 100, 0],
            SideSpeedShares: [0, 0.5, 1],
            MinPeakSideSpeed: 10,
            MaxPeakSideSpeed: 20,
            FallSpeed: 50);
        return new WorldFlares(replication, state, flight, collision: null, seed: 1);
    }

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
                    [new FloatCurveKey(0.3f, 1f, CurveInterpolation.Cubic, 0f, 0f), new FloatCurveKey(1f, 0f, CurveInterpolation.Cubic, 0f, 0f)],
                    Occluded: true),
                HurtsOwner: true,
                Effects: [],
                Damage: new ArcAttackDamage(ArcDamageType.Explosive, 1000)),
            Push: new JumpMinePush(ForceMagnitude.VeryHeavy, ForceMagnitude.VeryHeavy, Weakens: true),
            Leaves: null);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldFlares_Fire_rejects_non_finite_time_without_poisoning_cooldown(double now)
    {
        WorldFlares flares = CreateFlares();
        Assert.Throws<ArgumentOutOfRangeException>(() => flares.Fire(player: 1, pawn: 100, s_origin, now));
        Assert.Empty(flares.All);

        WorldFlare? valid = flares.Fire(player: 1, pawn: 100, s_origin, now: 10);
        Assert.NotNull(valid);
        Assert.Null(flares.Fire(player: 1, pawn: 100, s_origin, now: 11));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldFlares_Advance_and_State_reject_non_finite_time(double now)
    {
        WorldFlares flares = CreateFlares();
        WorldFlare? fired = flares.Fire(player: 1, pawn: 100, s_origin, now: 5);
        Assert.NotNull(fired);

        Assert.Throws<ArgumentOutOfRangeException>(() => flares.Advance(now));

        flares.Advance(fired!.LaunchedAt + 0.1);
        WorldFlare launched = flares.All[0];
        Assert.Throws<ArgumentOutOfRangeException>(() => flares.State(launched, now));

        FlareState state = flares.State(launched, fired.LaunchedAt + 0.5);
        Assert.True(double.IsFinite(state.Location.Z));
        Assert.True(double.IsFinite(state.Velocity.Z));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldTimedMines_reject_non_finite_time(double now)
    {
        List<RaidTimedMine> bursts = [];
        WorldTimedMines mines = new(bursts.Add);

        Assert.Throws<ArgumentOutOfRangeException>(() => mines.Place(TimedMineDefinition(), s_owner, s_origin, s_level, now));
        Assert.Empty(mines.All);

        RaidTimedMine placed = mines.Place(TimedMineDefinition(), s_owner, s_origin, s_level, now: 10);
        Assert.Throws<ArgumentOutOfRangeException>(() => mines.Step(now));
        Assert.Throws<ArgumentOutOfRangeException>(() => mines.Detonate(placed.Index, now));
        Assert.Throws<ArgumentOutOfRangeException>(() => mines.Remove(placed.Index, now));
        Assert.True(mines.All[placed.Index].Stands);
        Assert.Empty(bursts);

        mines.Step(17.7);
        Assert.Single(bursts);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WeaponRecoil_SwingStep_handles_non_finite_fire_rate_and_swing_speed(double bad)
    {
        RecoilProfile profile = new(
            [Key(0, 0), Key(1, 0)],
            new RecoilRange(-1, 1),
            [Key(0, 0), Key(1, 1)],
            new RecoilRange(1, 2),
            SwingSpeed: bad,
            RecoverySeconds: 0.2,
            RecoveryDelaySeconds: 0,
            ZoomGainMultiplier: 1,
            LerpSpeed: 0.25,
            Samples: 1);
        WeaponModDefinition fireRateMod = new("BadRateMod", 0, new WeaponModifiers(new Dictionary<WeaponStat, WeaponStatModifier> { [WeaponStat.FireRate] = new(0, 1, bad) }, null, null, 0));
        FirearmStats gun = Gun(recoil: profile, mods: [fireRateMod]);

        WeaponRecoil recoil = new();
        recoil = recoil.Advance(Tick(0, gun, s_gun) with { Fired = true });
        recoil = recoil.Advance(Tick(1, gun, s_gun) with { Fired = true });

        Assert.NotEqual(0UL, recoil.Flags & WeaponHandlingFields.SwingingFlag);
        Assert.True(double.IsFinite(Read(recoil.Values(), WeaponHandlingFields.YawSwingField, -Math.PI, Math.PI)));
        Assert.True(double.IsFinite(Read(recoil.Values(), WeaponHandlingFields.PitchSwingField, -Math.PI, Math.PI)));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WeaponRecoil_Recover_handles_non_finite_recovery_seconds(double bad)
    {
        RecoilProfile profile = new(
            [Key(0, 0), Key(4, 4)],
            new RecoilRange(-1, 1),
            [Key(0, 0), Key(4, 8)],
            new RecoilRange(1, 3),
            SwingSpeed: 4,
            RecoverySeconds: bad,
            RecoveryDelaySeconds: 0,
            ZoomGainMultiplier: 1,
            LerpSpeed: 0.25,
            Samples: 4);
        FirearmStats gun = Gun(recoil: profile);

        WeaponRecoil recoil = new WeaponRecoil().Advance(Tick(0, gun, s_gun) with { Fired = true });
        Assert.Equal(0UL, recoil.Flags & WeaponHandlingFields.RecoversFlag);

        recoil = recoil.Advance(Tick(1, gun, s_gun));
        Assert.Equal(0UL, recoil.Flags & WeaponHandlingFields.RecoversFlag);
        Assert.True(double.IsFinite(Read(recoil.Values(), WeaponHandlingFields.RecoilPitchField, -WeaponHandlingFields.MostRecoil, WeaponHandlingFields.MostRecoil)));
    }
}
