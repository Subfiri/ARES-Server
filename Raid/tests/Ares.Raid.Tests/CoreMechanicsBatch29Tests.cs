using System.Numerics;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for push, position-reseed, and rope-swing guards (no game data required).</summary>
public sealed class CoreMechanicsBatch29Tests
{
    [Fact]
    public void Push_guards_non_finite_direction_and_throw_velocity()
    {
        Assert.False(new Push(ForceMagnitude.Medium, new Vector3D(double.NaN, 0, 0)).Counts);
        Assert.False(new Push(ForceMagnitude.Medium, new Vector3D(double.PositiveInfinity, 1, 0)).Counts);
        Assert.False(new Push(ForceMagnitude.Custom, new Vector3D(1, 0, 0)) { Speed = double.PositiveInfinity }.Counts);
        Assert.Equal(Push.None, Push.Throw(new Vector3D(double.NaN, 0, 0)));
        Assert.Equal(Push.None, Push.Throw(new Vector3D(0, double.PositiveInfinity, 0)));

        Push valid = Push.Throw(new Vector3D(300, 400, 0));
        Assert.True(valid.Counts);
        Assert.Equal(500, valid.Speed, precision: 6);
    }

    [Fact]
    public void PositionReseed_guards_non_finite_error_and_ground_normal()
    {
        PositionReseed nanError = new(1, new Vector3D(double.NaN, 0, 10), Airborne: false, default, Yaw: 0, Speed: 100, ReportedSpeed: 100, new Vector3(0, 0, 1));
        Assert.Equal(0, nanError.Distance);
        Assert.Equal(PositionReseedKind.Height, nanError.Kind);

        PositionReseed infError = new(2, new Vector3D(0, double.PositiveInfinity, 0), Airborne: false, default, Yaw: 0, Speed: 100, ReportedSpeed: 100, new Vector3(0, 0, 1));
        Assert.Equal(0, infError.Distance);

        PositionReseed nanNormal = new(3, new Vector3D(0, 0, 20), Airborne: false, default, Yaw: 0, Speed: 100, ReportedSpeed: 100, new Vector3(0, 0, float.NaN));
        Assert.Equal(0, nanNormal.SlopeDegrees);
        Assert.Equal(PositionReseedKind.Height, nanNormal.Kind);
    }

    [Fact]
    public void RopeSwing_guards_non_finite_rope_length_and_move_input()
    {
        GrappleRope validRope = new(new Vector3D(0, 0, 500), WorkingLength: 300);
        Assert.True(validRope.IsTaut(default));
        Assert.False(validRope.IsTaut(new Vector3D(double.PositiveInfinity, 0, 0)));
        Assert.False(validRope.IsTaut(new Vector3D(double.NaN, 0, 0)));
        Assert.False((validRope with { WorkingLength = double.NaN }).IsTaut(default));
        Assert.False((validRope with { WorkingLength = double.PositiveInfinity }).IsTaut(default));

        Assert.False(new RopeSwingInput(Throttle: double.NaN, Strafe: 0, ControlYaw: 0).HasMoveInput);
        Assert.False(new RopeSwingInput(Throttle: double.PositiveInfinity, Strafe: 0, ControlYaw: 0).HasMoveInput);
        Assert.False(new RopeSwingInput(Throttle: 0, Strafe: double.NegativeInfinity, ControlYaw: 0).HasMoveInput);
        Assert.True(new RopeSwingInput(Throttle: 0.5, Strafe: 0, ControlYaw: 0).HasMoveInput);
    }
}
