using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for fall-damage, wall-run, and knockback input guards (no game data required).</summary>
public sealed class CoreMechanicsBatch18Tests
{
    [Fact]
    public void FallDamage_guards_non_finite_heights_health_and_invalid_multipliers()
    {
        FallDamageModifiers badAddend = FallDamageModifiers.None with { HeightAddend = double.NaN };
        Assert.Equal(0, FallDamage.DamageHeight(double.NaN, FallDamageModifiers.None));
        Assert.Equal(1000, FallDamage.DamageHeight(1000, badAddend));

        Assert.Equal(0, FallDamage.Damage(double.NaN, health: 100, damageMultiplier: 1));
        Assert.Equal(0, FallDamage.Damage(1000, health: double.NaN, damageMultiplier: 1));

        double baseline = FallDamage.Damage(1000, health: 100, damageMultiplier: FallDamageParameters.DefaultDamageMultiplier);
        Assert.Equal(baseline, FallDamage.Damage(1000, health: 100, damageMultiplier: double.NaN));
        Assert.Equal(baseline, FallDamage.Damage(1000, health: 100, damageMultiplier: -2));
        Assert.True(FallDamage.Damage(1000, health: 100, damageMultiplier: -2) >= 0);
    }

    [Fact]
    public void WallRunMovement_guards_non_finite_step_and_direction_inputs()
    {
        WallRunState run = new(new Vector3D(1, 0, 0), EntryClimb: 300, Ticks: 1);
        Vector3D velocity = new(0, 100, 200);

        Assert.Equal(velocity, WallRunMovement.Velocity(run, velocity, seconds: 0));
        Assert.Equal(velocity, WallRunMovement.Velocity(run, velocity, seconds: -0.05));
        Assert.Equal(velocity, WallRunMovement.Velocity(run, velocity, seconds: double.NaN));

        Vector3D jumpNaNInput = WallRunMovement.JumpDirection(run, new Vector3D(double.NaN, 0, 0));
        Assert.True(double.IsFinite(jumpNaNInput.X) && double.IsFinite(jumpNaNInput.Y));
        Assert.Equal(1, jumpNaNInput.X, precision: 6);
        Assert.Equal(0, jumpNaNInput.Y, precision: 6);

        WallRunState badNormal = new(new Vector3D(double.NaN, 0, 0), EntryClimb: 300);
        Vector3D jumpBadNormal = WallRunMovement.JumpDirection(badNormal, new Vector3D(1, 0, 0));
        Assert.Equal(new Vector3D(1, 0, 0), jumpBadNormal);
    }

    [Fact]
    public void KnockbackMovement_SideOf_guards_non_finite_direction_and_heading()
    {
        Assert.Equal((KnockbackSide.Forward, 0), KnockbackMovement.SideOf(new Vector3D(double.NaN, 0, 0), heading: 0));
        Assert.Equal((KnockbackSide.Forward, 0), KnockbackMovement.SideOf(new Vector3D(1, 0, 0), heading: double.NaN));
        Assert.Equal((KnockbackSide.Forward, 0), KnockbackMovement.SideOf(new Vector3D(0, double.PositiveInfinity, 0), heading: 0));

        (KnockbackSide side, double turn) = KnockbackMovement.SideOf(new Vector3D(1, 0, 0), heading: 0);
        Assert.Equal(KnockbackSide.Forward, side);
        Assert.Equal(0, turn, precision: 6);
    }
}
