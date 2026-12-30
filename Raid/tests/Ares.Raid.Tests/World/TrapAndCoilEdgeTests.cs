using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

public sealed class TrapAndCoilEdgeTests
{
    private static readonly RoundShooter s_owner = new(Id: 1, Pawn: 10, Target: 100, Location: new Vector3D(0, 0, 0), Vanished: false);

    private static DeployPlacementRules DefaultPlacement => new(Range: 300);

    private static DeployableTrapDefinition MakeSoundTrap() => new(
        TechnicalName: "DA_Item_Deployable_SoundTrap",
        ItemClass: "SoundTrap",
        AssetId: 1,
        ActorClass: "BP_WItem_Deployable_SoundTrap_C",
        HoldDuration: 0,
        Cooldown: 0,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: false,
        Placement: DefaultPlacement,
        ServerTriggers: [],
        WatchRadius: 400);

    private static DeployableTrapDefinition MakeLaserTrap() => new(
        TechnicalName: "DA_Item_LaserTrap_Test",
        ItemClass: "LaserTrap",
        AssetId: 2,
        ActorClass: "BP_LaserTrap_Test_C",
        HoldDuration: 0,
        Cooldown: 0,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: false,
        Placement: DefaultPlacement,
        ServerTriggers:
        [
            new DeployableTrapTriggerStep(OptionalName: WorldLaserTraps.OnArmedServer, WithDelay: 0),
            new DeployableTrapTriggerStep(OptionalName: WorldLaserTraps.OnTriggeredServer, WithDelay: 0),
            new DeployableTrapTriggerStep(OptionalName: WorldLaserTraps.OnHealthDepletedArmed, WithDelay: 0),
        ],
        MaxHealth: 30,
        Leaves: "Grenade");

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SoundTrap_Place_RejectsInvalidInterval(double invalidInterval)
    {
        WorldSoundTraps traps = new(() => [], (_, _) => false, _ => { });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            traps.Place(MakeSoundTrap(), s_owner, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0, periodicEffectsInterval: invalidInterval));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-10.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SoundTrap_Place_RejectsInvalidMaxHealth(double invalidHealth)
    {
        WorldSoundTraps traps = new(() => [], (_, _) => false, _ => { });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            traps.Place(MakeSoundTrap(), s_owner, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0, maxHealth: invalidHealth));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SoundTrap_Hit_IgnoresInvalidDamageAndPreservesHealth(double invalidDamage)
    {
        WorldSoundTraps traps = new(() => [], (_, _) => false, _ => { });
        RaidSoundTrap placed = traps.Place(MakeSoundTrap(), s_owner, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0, maxHealth: 30);

        Assert.False(traps.Hit(placed.Index, invalidDamage, by: 2, world: 1));
        Assert.Equal(30, traps.All[placed.Index].Health);
        Assert.False(traps.All[placed.Index].Gone);

        Assert.True(traps.Hit(placed.Index, 30, by: 2, world: 2));
        Assert.True(traps.All[placed.Index].Gone);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void LaserTrap_Hit_IgnoresInvalidDamageAndPreservesHealth(double invalidDamage)
    {
        WorldLaserTraps traps = new((_, _) => false, _ => { });
        RaidLaserTrap placed = traps.Place(MakeLaserTrap(), s_owner, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0);
        Assert.True(traps.Arm(placed.Index, world: 1));

        Assert.False(traps.Hit(placed.Index, invalidDamage, by: 2, world: 2));
        Assert.Equal(30, traps.All[placed.Index].Health);
        Assert.Equal(LaserTrapPhase.Armed, traps.All[placed.Index].Phase);

        Assert.True(traps.Hit(placed.Index, 30, by: 2, world: 3));
        Assert.Equal(LaserTrapPhase.Triggered, traps.All[placed.Index].Phase);
    }

    [Theory]
    [InlineData(double.NaN, 1.0, 2.0, 0.5)]
    [InlineData(double.PositiveInfinity, 1.0, 2.0, 0.5)]
    [InlineData(300.0, double.NaN, 2.0, 0.5)]
    [InlineData(300.0, double.PositiveInfinity, 2.0, 0.5)]
    [InlineData(300.0, 1.0, double.NaN, 0.5)]
    [InlineData(300.0, 1.0, double.PositiveInfinity, 0.5)]
    [InlineData(300.0, 1.0, 2.0, double.NaN)]
    [InlineData(300.0, 1.0, 2.0, double.PositiveInfinity)]
    public void TeslaCoilTrapConfig_Validate_RejectsNonFiniteParameters(
        double rangeCm,
        double cooldownSeconds,
        double stunDurationSeconds,
        double stunThrust)
    {
        TeslaCoilTrapConfig config = new(
            RangeCm: rangeCm,
            MaxTargets: 2,
            CooldownSeconds: cooldownSeconds,
            StunDurationSeconds: stunDurationSeconds,
            StunThrust: stunThrust,
            InitialCharges: 3);

        Assert.Throws<ArgumentOutOfRangeException>(config.Validate);
    }

    [Fact]
    public void TeslaCoilTrapConfig_Validate_AcceptsValidFiniteConfig()
    {
        TeslaCoilTrapConfig config = new(
            RangeCm: 500,
            MaxTargets: 2,
            CooldownSeconds: 3.0,
            StunDurationSeconds: 1.5,
            StunThrust: 0.25,
            InitialCharges: 3);

        config.Validate();
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void TeslaCoilTrap_RejectsNonFinitePlacedAtAndIgnoresNonFiniteNow(double badTime)
    {
        TeslaCoilTrapConfig config = new(
            RangeCm: 500,
            MaxTargets: 2,
            CooldownSeconds: 3.0,
            StunDurationSeconds: 1.5,
            StunThrust: 0.25,
            InitialCharges: 2);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TeslaCoilTrap(1, new Vector3D(0, 0, 0), config, badTime));

        TeslaCoilTrap trap = new(1, new Vector3D(0, 0, 0), config, placedAt: 10.0);
        TeslaCoilTarget target = new(ArcIndex: 7, Position: new Vector3D(100, 0, 0));
        List<int> stunned = [];

        Assert.Null(trap.TryDischarge(badTime, [target], (arcIndex, _, _) => stunned.Add(arcIndex)));
        Assert.Empty(stunned);
        Assert.Equal(2, trap.RemainingCharges);
        Assert.Equal(TeslaCoilTrapPhase.Armed, trap.Phase);

        TeslaCoilDischarge? first = trap.TryDischarge(10.0, [target], (arcIndex, _, _) => stunned.Add(arcIndex));
        Assert.NotNull(first);
        Assert.Equal(TeslaCoilTrapPhase.Cooldown, trap.Phase);

        trap.Advance(badTime);
        Assert.Equal(TeslaCoilTrapPhase.Cooldown, trap.Phase);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void TeslaCoilTrap_IgnoresTargetsWithNonFiniteCoordinates(double badCoord)
    {
        TeslaCoilTrapConfig config = new(
            RangeCm: 500,
            MaxTargets: 2,
            CooldownSeconds: 3.0,
            StunDurationSeconds: 1.5,
            StunThrust: 0.25,
            InitialCharges: 2);

        TeslaCoilTrap trap = new(1, new Vector3D(0, 0, 0), config, placedAt: 0.0);
        TeslaCoilTarget[] candidates =
        [
            new(ArcIndex: 1, Position: new Vector3D(badCoord, 0, 0)),
            new(ArcIndex: 2, Position: new Vector3D(100, 0, 0)),
        ];

        TeslaCoilDischarge? discharge = trap.TryDischarge(0.0, candidates, (_, _, _) => { });
        Assert.NotNull(discharge);
        Assert.Equal([2], discharge.TargetArcIndices);
    }
}
