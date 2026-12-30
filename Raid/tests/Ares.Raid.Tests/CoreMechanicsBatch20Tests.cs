using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for slide movement, grappling hook aim, and zipline frame guards (no game data required).</summary>
public sealed class CoreMechanicsBatch20Tests
{
    [Fact]
    public void SlideMovement_guards_invalid_maximum_speed_and_non_finite_inputs()
    {
        Vector3D forward = new(1, 0, 0);
        SlideMovementParameters zeroMax = new(MaximumSpeed: 0, FrictionMultiplier: 1);
        SlideMovementParameters badFriction = new(MaximumSpeed: 1000, FrictionMultiplier: double.NaN);

        Assert.Equal(default, SlideMovement.InitialBoost(forward, speed: 500, zeroMax, seconds: 0));
        Assert.Equal(default, SlideMovement.InitialBoost(forward, speed: double.NaN, SlideMovementParameters.Default, seconds: 0));

        Assert.Equal(default, SlideMovement.Momentum(forward, speed: 500, zeroMax));
        Assert.Equal(default, SlideMovement.Momentum(forward, speed: double.PositiveInfinity, SlideMovementParameters.Default));

        Assert.Equal(0, SlideMovement.SlowdownRate(steepness: 0, speed: 500, zeroMax));
        Assert.Equal(0, SlideMovement.SlowdownRate(steepness: 0, speed: 500, badFriction));
        Assert.Equal(0, SlideMovement.SlowdownRate(steepness: double.NaN, speed: 500, SlideMovementParameters.Default));

        float accumulated = SlideMovement.AccumulateSlowdown(float.NaN, steepness: 0, speed: 500, SlideMovementParameters.Default, seconds: 0.05f);
        Assert.True(float.IsFinite(accumulated));
        Assert.InRange(accumulated, 0f, 1f);
    }

    [Fact]
    public void GrapplingHookControls_Aim_guards_non_finite_angles()
    {
        GrapplingHookControls nanYaw = new(InHand: null, FireDown: false, SecondaryPressed: false, GrappleReport.Stowed, default, double.NaN, 0);
        GrapplingHookControls infPitch = new(InHand: null, FireDown: false, SecondaryPressed: false, GrappleReport.Stowed, default, 0, double.PositiveInfinity);
        Assert.Equal(new Vector3D(1, 0, 0), nanYaw.Aim);
        Assert.Equal(new Vector3D(1, 0, 0), infPitch.Aim);

        GrapplingHookControls forward = new(InHand: null, FireDown: false, SecondaryPressed: false, GrappleReport.Stowed, default, 0, 0);
        Assert.Equal(1, forward.Aim.X, precision: 6);
        Assert.Equal(0, forward.Aim.Y, precision: 6);
        Assert.Equal(0, forward.Aim.Z, precision: 6);
    }

    [Fact]
    public void ZiplineLine_Between_guards_non_finite_endpoints_and_threshold()
    {
        Vector3D start = new(0, 0, 0);
        Vector3D badEnd = new(double.NaN, 100, 0);
        ZiplineLine badLine = ZiplineLine.Between(start, badEnd, new Rotator(0, 0, 0), [], double.NaN);
        Assert.Equal(0, badLine.Length);
        Assert.Equal(new Rotator(0, 0, 0), badLine.Rotation);
        Assert.Equal(0, badLine.ForcedTravelDirectionThresholdHome);

        ZiplineLine validLine = ZiplineLine.Between(start, new Vector3D(100, 0, 0), new Rotator(0, 0, 0), [], double.PositiveInfinity);
        Assert.Equal(100, validLine.Length, precision: 6);
        Assert.Equal(0, validLine.ForcedTravelDirectionThresholdHome);
    }
}
