using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for interaction-movement, snap-hook movement, and vault-detection guards (no game data required).</summary>
public sealed class CoreMechanicsBatch35Tests
{
    [Fact]
    public void InteractionMovement_StillAcceptable_guards_non_finite_strength()
    {
        Assert.Null(InteractionMovement.StillAcceptable(InputDirection.Forward, InputDirection.Forward, double.NaN));
        Assert.Null(InteractionMovement.StillAcceptable(InputDirection.Forward, InputDirection.Forward, double.PositiveInfinity));
        Assert.Equal(InputDirection.None, InteractionMovement.StillAcceptable(InputDirection.Forward, InputDirection.Left, 0));
        Assert.Equal(InputDirection.Forward, InteractionMovement.StillAcceptable(InputDirection.Forward, InputDirection.Forward, 1));
    }

    [Fact]
    public void SnapHookMovement_guards_time_overflow_and_non_finite_begin_delta()
    {
        SnapHookTarget nearMax = new(new Vector3D(100, 0, 0), CreatedAt: int.MaxValue - 1, Speed: 500, AllowedWiggleSpeed: 50);
        Assert.True(SnapHookMovement.CanStart(nearMax, time: int.MaxValue));
        Assert.False(SnapHookMovement.CanStart(nearMax, time: int.MaxValue - 2));

        SnapHookState fromNaN = SnapHookMovement.Begin(nearMax with { Position = new Vector3D(double.NaN, 0, 0) }, default);
        Assert.Equal(default, fromNaN.PullDirection);

        SnapHookState fromInf = SnapHookMovement.Begin(nearMax, new Vector3D(double.NegativeInfinity, 0, 0));
        Assert.Equal(default, fromInf.PullDirection);
    }

    [Fact]
    public void VaultDetection_guards_non_finite_floor_distance_fall_speed_and_horizontal_speed()
    {
        MovementInput jumping = new(Frame: 10, Forward: 0, Right: 0, Buttons: MovementButtons.Jump);
        Assert.False(VaultDetection.ShouldAttempt(jumping, default, frame: 10, jumpPressedAt: null, jumpTakeOffAt: null, floorDistance: double.PositiveInfinity));
        Assert.False(VaultDetection.ShouldAttempt(jumping, default, frame: 10, jumpPressedAt: null, jumpTakeOffAt: null, floorDistance: double.NaN));

        Assert.False(VaultDetection.FallSlowEnough(new Vector3D(0, 0, double.NaN)));
        Assert.False(VaultDetection.FallSlowEnough(new Vector3D(0, 0, double.PositiveInfinity)));
        Assert.True(VaultDetection.FallSlowEnough(new Vector3D(0, 0, 0)));

        Assert.Equal(VaultParameters.MinimumHeightAtRest, VaultDetection.MinimumHeight(double.NaN));
        Assert.Equal(VaultParameters.MinimumHeightAtRest, VaultDetection.MinimumHeight(double.PositiveInfinity));
    }
}
