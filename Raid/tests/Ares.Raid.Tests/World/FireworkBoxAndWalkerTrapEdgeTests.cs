using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

public sealed class FireworkBoxAndWalkerTrapEdgeTests
{
    private static DeployableTrapDefinition MakeTrap(double? maxHealth = 25) => new(
        TechnicalName: "DA_Item_RemoteTrap_FireworkBox",
        ItemClass: "FireworkBox",
        AssetId: 1,
        ActorClass: "BP_FireworkBox_C",
        HoldDuration: 0,
        Cooldown: 0,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: false,
        Placement: new DeployPlacementRules(Range: 300),
        ServerTriggers: [],
        MaxHealth: maxHealth);

    private static FireworkBoxCadence ValidCadence(
        double firstRocketDelay = 0.5,
        double delayBetweenRockets = 0.25,
        double soundPingRadius = 500,
        double burnRadius = 150,
        double burnDamage = 10) => new(
        RocketsToFire: 3,
        FirstRocketDelay: firstRocketDelay,
        DelayBetweenRockets: delayBetweenRockets,
        SoundPingRadius: soundPingRadius,
        BurnRadius: burnRadius,
        BurnDamage: burnDamage);

    [Theory]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void FireworkBox_Place_RejectsInvalidFirstRocketDelay(double invalidDelay)
    {
        FireworkBoxTraps traps = new();

        Assert.Throws<ArgumentException>(() =>
            traps.Place(MakeTrap(), ValidCadence(firstRocketDelay: invalidDelay), owner: 1, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void FireworkBox_Place_RejectsInvalidDelayBetweenRockets(double invalidDelay)
    {
        FireworkBoxTraps traps = new();

        Assert.Throws<ArgumentException>(() =>
            traps.Place(MakeTrap(), ValidCadence(delayBetweenRockets: invalidDelay), owner: 1, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0));
    }

    [Theory]
    [InlineData(double.NaN, 150, 10)]
    [InlineData(double.PositiveInfinity, 150, 10)]
    [InlineData(500, double.NaN, 10)]
    [InlineData(500, double.PositiveInfinity, 10)]
    [InlineData(500, 150, double.NaN)]
    [InlineData(500, 150, double.PositiveInfinity)]
    public void FireworkBox_Place_RejectsNonFiniteRadiiOrDamage(double soundPing, double burnRadius, double burnDamage)
    {
        FireworkBoxTraps traps = new();

        Assert.Throws<ArgumentException>(() =>
            traps.Place(MakeTrap(), ValidCadence(soundPingRadius: soundPing, burnRadius: burnRadius, burnDamage: burnDamage), owner: 1, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void FireworkBox_Place_RejectsNonFiniteWorldTime(double invalidWorld)
    {
        FireworkBoxTraps traps = new();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            traps.Place(MakeTrap(), ValidCadence(), owner: 1, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: invalidWorld));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void FireworkBox_Hit_IgnoresInvalidDamageAndDoesNotDestroy(double invalidDamage)
    {
        FireworkBoxTraps traps = new();
        FireworkBoxTrap placed = traps.Place(MakeTrap(25), ValidCadence(), owner: 1, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0);

        Assert.False(traps.Hit(placed.Index, invalidDamage));
        Assert.Equal(25, traps.All[placed.Index].Health);
        Assert.Equal(FireworkBoxPhase.Standing, traps.All[placed.Index].Phase);

        Assert.True(traps.Hit(placed.Index, 25));
        Assert.Equal(FireworkBoxPhase.Destroyed, traps.All[placed.Index].Phase);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WalkerInteriorTrapRuntime_SamplesReturnFiniteValues_ForNonFiniteTime(double invalidTime)
    {
        WalkerCompactorSample compactor = WalkerInteriorTrapRuntime.SampleCompactor(invalidTime);
        Assert.True(double.IsFinite(compactor.TravelDistanceCm));
        Assert.False(compactor.CompactorKillboxActive);
        Assert.False(compactor.MachineryKillboxActive);

        WalkerElectrofieldSample electro = WalkerInteriorTrapRuntime.SampleElectrofield(invalidTime);
        Assert.True(double.IsFinite(electro.AngleDegrees));

        double lift = WalkerInteriorTrapRuntime.SamplePistonLiftCm(invalidTime);
        Assert.True(double.IsFinite(lift));
    }
}
