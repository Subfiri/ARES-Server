using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for air-motion, scramble-movement, and ice-movement guards (no game data required).</summary>
public sealed class CoreMechanicsBatch23Tests
{
    [Fact]
    public void AirMotion_Next_treats_non_finite_heights_as_unknown()
    {
        AirMotion start = new(JumpTicks: 4, FallTicks: 3, RecoveryTicks: 1);
        Vector3D ok = new(0, 0, 100);

        AirMotion nanFirst = start.Next(jumpPressed: false, fireBlocked: false, new Vector3D(0, 0, double.NaN), ok, ok);
        Assert.Equal(new AirMotion(JumpTicks: 3, FallTicks: 3, RecoveryTicks: 1), nanFirst);

        AirMotion infSecond = start.Next(jumpPressed: true, fireBlocked: false, ok, new Vector3D(0, 0, double.PositiveInfinity), ok);
        Assert.Equal(9, infSecond.JumpTicks);
        Assert.Equal(3, infSecond.FallTicks);

        AirMotion nanThird = start.Next(jumpPressed: false, fireBlocked: false, ok, ok, new Vector3D(0, 0, double.NaN));
        Assert.Equal(new AirMotion(JumpTicks: 3, FallTicks: 3, RecoveryTicks: 1), nanThird);
    }

    [Fact]
    public void ScrambleMovement_Push_guards_invalid_step_normal_and_force()
    {
        ScrambleStatus tumbling = new(ScrambleState.Tumbling, Timer: 100, DecayTimer: 0, Force: 0.5);
        Vector3D normal = new(0.7, 0, 0.714);
        Vector3D velocity = new(10, 0, 0);

        Assert.Equal((velocity, tumbling), ScrambleMovement.Push(tumbling, normal, seconds: 0, velocity));
        Assert.Equal((velocity, tumbling), ScrambleMovement.Push(tumbling, normal, seconds: -0.05, velocity));
        Assert.Equal((velocity, tumbling), ScrambleMovement.Push(tumbling, normal, seconds: double.NaN, velocity));
        Assert.Equal((velocity, tumbling), ScrambleMovement.Push(tumbling, new Vector3D(double.NaN, 0, 1), seconds: 0.05, velocity));

        ScrambleStatus nanForce = tumbling with { Force = double.NaN };
        (Vector3D pushed, ScrambleStatus after) = ScrambleMovement.Push(nanForce, normal, seconds: 0.05, velocity);
        Assert.True(double.IsFinite(pushed.X) && double.IsFinite(pushed.Y) && double.IsFinite(pushed.Z));
        Assert.True(double.IsFinite(after.Force));
        Assert.InRange(after.Force, 0, 1);
    }

    [Fact]
    public void IceMovement_OnGround_guards_negative_or_non_finite_parameters()
    {
        GroundMovementParameters ground = GroundMovementParameters.Crouched;
        IceMovementParameters validIce = IceMovementParameters.General;

        Assert.Equal(ground, IceMovement.OnGround(ground, IceMovementParameters.Surface, materialFriction: -1f, validIce));
        Assert.Equal(ground, IceMovement.OnGround(ground, IceMovementParameters.Surface, materialFriction: float.NaN, validIce));

        IceMovementParameters badFriction = validIce with { FrictionMultiplier = double.NaN };
        IceMovementParameters badAccel = validIce with { AccelerationMultiplier = -0.5 };
        Assert.Equal(ground, IceMovement.OnGround(ground, IceMovementParameters.Surface, materialFriction: 0.5f, badFriction));
        Assert.Equal(ground, IceMovement.OnGround(ground, IceMovementParameters.Surface, materialFriction: 0.5f, badAccel));

        GroundMovementParameters iced = IceMovement.OnGround(ground, IceMovementParameters.Surface, materialFriction: 0.5f, validIce);
        Assert.Equal((float)(0.5f * validIce.FrictionMultiplier), iced.Friction, precision: 5);
    }
}
