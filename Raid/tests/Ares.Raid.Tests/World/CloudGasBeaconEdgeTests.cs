using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class CloudGasBeaconEdgeTests
{
    private static GasCloudDefinition MakeGasCloud(double seconds = 10.0, double doseInterval = 1.0) =>
        new("BP_GasCloud_C", Radius: 300, DoseInterval: doseInterval, Seconds: seconds, Effect: null);

    [Theory]
    [InlineData(0.0)]
    [InlineData(-50.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SmokeGrenadeVolumes_Spread_RejectsInvalidRadius(double invalidRadius)
    {
        SmokeGrenadeVolumes volumes = new();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            volumes.Spread(new Vector3D(0, 0, 0), radius: invalidRadius, seconds: 10.0, world: 0.0));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SmokeGrenadeVolumes_Spread_RejectsInvalidSeconds(double invalidSeconds)
    {
        SmokeGrenadeVolumes volumes = new();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            volumes.Spread(new Vector3D(0, 0, 0), radius: 300.0, seconds: invalidSeconds, world: 0.0));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SmokeGrenadeVolumes_Spread_RejectsNonFiniteWorldTime(double invalidWorld)
    {
        SmokeGrenadeVolumes volumes = new();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            volumes.Spread(new Vector3D(0, 0, 0), radius: 300.0, seconds: 10.0, world: invalidWorld));
    }

    [Fact]
    public void SmokeGrenadeVolumes_Spread_And_Advance_WorkNormallyForFiniteValues()
    {
        SmokeGrenadeVolumes volumes = new();
        volumes.Spread(new Vector3D(0, 0, 0), radius: 300.0, seconds: 10.0, world: 5.0);

        Assert.Single(volumes.Live);
        Assert.Single(volumes.Active);
        Assert.True(volumes.Blocks(new Vector3D(-400, 0, 0), new Vector3D(400, 0, 0)));

        volumes.Advance(15.0);
        Assert.Empty(volumes.Live);
        Assert.Empty(volumes.Active);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldGasClouds_Spread_RejectsInvalidDuration(double invalidSeconds)
    {
        WorldGasClouds clouds = new(_ => { });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            clouds.Spread(MakeGasCloud(seconds: invalidSeconds), new Vector3D(0, 0, 0), world: 0.0));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldGasClouds_Spread_RejectsInvalidDoseInterval(double invalidInterval)
    {
        WorldGasClouds clouds = new(_ => { });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            clouds.Spread(MakeGasCloud(doseInterval: invalidInterval), new Vector3D(0, 0, 0), world: 0.0));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldGasClouds_Spread_RejectsNonFiniteWorldTime(double invalidWorld)
    {
        WorldGasClouds clouds = new(_ => { });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            clouds.Spread(MakeGasCloud(), new Vector3D(0, 0, 0), world: invalidWorld));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldBeacons_Place_RejectsNonFiniteWorldTime(double invalidWorld)
    {
        WorldBeacons beacons = new();
        PlacedBeacon placed = new(default!, new DeployPlacement(new Vector3D(0, 0, 0), new Rotator(0, 0, 0)), Frame: 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => beacons.Place(owner: 1, placed, world: invalidWorld));
    }
}
