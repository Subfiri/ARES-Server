using System.Numerics;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class GrenadeBallZiplineEdgeTests
{
    private static readonly RoundShooter s_owner = new(Id: 1, Pawn: 10, Target: 100, Location: new Vector3D(0, 0, 0), Vanished: false);

    private static ThrowableDefinition MakeTimedGrenade() => new(
        TechnicalName: "DA_Item_Throwable_TestFrag",
        ItemClass: "Throwable",
        AssetId: 1,
        ThrowActorClass: "BP_TestFrag_C",
        RemoteTrigger: false,
        ThrowingDuration: 0.5,
        MaxLaunchVelocity: 1200,
        LowestLaunchVelocityFactor: 0.25,
        SpawnOnThrow: true,
        TriggerType: "Start",
        FuseSeconds: 2.5,
        Blast: new JumpMineBlast(
            new BlastArea("GETT_Test_C", 400, [], true),
            true,
            [],
            new ArcAttackDamage(ArcDamageType.Explosive, 80)));

    [Theory]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldGrenades_Throw_RejectsInvalidChargeFactor(double invalidCharge)
    {
        WorldGrenades grenades = new(collision: null, _ => { });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            grenades.Throw(s_owner, MakeTimedGrenade(), new Vector3D(0, 0, 100), new Vector3D(1, 0, 0), radius: 8, now: 0, chargeFactor: invalidCharge));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldGrenades_Throw_RejectsNonFiniteWorldTime(double invalidNow)
    {
        WorldGrenades grenades = new(collision: null, _ => { });

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            grenades.Throw(s_owner, MakeTimedGrenade(), new Vector3D(0, 0, 100), new Vector3D(1, 0, 0), radius: 8, now: invalidNow));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-2.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldGrenades_Rolled_LeavesVelocityAndSpinUnchanged_WhenRadiusInvalid(double invalidRadius)
    {
        Vector3D velocity = new(300, 0, 0);
        Vector3D spin = new(0, 2, 0);

        (Vector3D outVelocity, Vector3D outSpin) = WorldGrenades.Rolled(velocity, spin, Vector3.UnitZ, invalidRadius);

        Assert.Equal(velocity, outVelocity);
        Assert.Equal(spin, outSpin);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void BouncingBall_Steps_ReturnsZero_ForInvalidDuration(double invalidSeconds)
    {
        Assert.Equal(0, BouncingBall.Steps(invalidSeconds));
    }

    [Fact]
    public void BouncingBall_Steps_ReturnsExpectedWholeSteps_ForValidDuration()
    {
        Assert.Equal(30, BouncingBall.Steps(1.0));
        Assert.Equal(15, BouncingBall.Steps(0.5));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldPlacedZiplines_Place_RejectsNonFiniteWorldTime(double invalidWorld)
    {
        WorldPlacedZiplines ziplines = new(most: 4);
        DeployableZiplineDefinition definition = new(
            TechnicalName: "DA_Item_Zipline",
            ItemClass: "Zipline",
            ConsumedOnUse: true,
            Reach: 1000,
            Shortest: 100,
            Longest: 2000,
            Start: default!,
            End: default!,
            LineClass: "BP_ZiplineLine_C",
            DeploymentTime: 1.0,
            ThresholdHome: 0.5,
            BlockedOn: []);
        ZiplinePlace place = new(default, []);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ziplines.Place(s_owner, definition, place, invalidWorld));
    }
}
