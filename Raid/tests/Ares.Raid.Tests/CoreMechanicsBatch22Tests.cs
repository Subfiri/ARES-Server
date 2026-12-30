using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for dodge-roll, shield-slowdown, and reported-speed guards (no game data required).</summary>
public sealed class CoreMechanicsBatch22Tests
{
    [Fact]
    public void DodgeRollMovement_Begin_guards_non_finite_velocity()
    {
        MovementInput idle = default;
        DodgeRollState fromNaN = DodgeRollMovement.Begin(DodgeRollKind.Standard, idle, yaw: 0, new Vector3D(double.NaN, 0, 0), facing: 0);
        Assert.True(double.IsFinite(fromNaN.Direction.X) && double.IsFinite(fromNaN.Direction.Y));
        Assert.Equal(1, fromNaN.Direction.X, precision: 6);
        Assert.Equal(0, fromNaN.Direction.Y, precision: 6);

        DodgeRollState fromInf = DodgeRollMovement.Begin(DodgeRollKind.Standard, idle, yaw: 0, new Vector3D(double.PositiveInfinity, 10, 0), facing: Math.PI / 2);
        Assert.True(double.IsFinite(fromInf.Direction.X) && double.IsFinite(fromInf.Direction.Y));
        Assert.Equal(0, fromInf.Direction.X, precision: 6);
        Assert.Equal(1, fromInf.Direction.Y, precision: 6);
    }

    [Fact]
    public void ShieldSlowdown_Of_clamps_share_and_guards_non_finite_multipliers()
    {
        ShieldDefinition shield = new(
            "BP_TestShield",
            MaxArmorHealth: 50,
            DamageMitigationPerPlate: 0.4,
            DurabilityLossFromArmorDamage: 1,
            ArmorZones: [],
            EquipChargeUp: new ShieldChargeUp(10, 1, 0),
            RunSpeedMultiplier: 0.8,
            SprintSpeedMultiplier: double.NaN);

        ShieldSlowdown negativeShare = ShieldSlowdown.Of(shield, share: -2);
        Assert.Equal(1f, negativeShare.Run, precision: 5);
        Assert.Equal(1f, negativeShare.Sprint, precision: 5);

        ShieldSlowdown highShare = ShieldSlowdown.Of(shield, share: 5);
        Assert.Equal(0.8f, highShare.Run, precision: 5);
        Assert.Equal(1f, highShare.Sprint, precision: 5);

        ShieldSlowdown nanShare = ShieldSlowdown.Of(shield, share: double.NaN);
        Assert.Equal(0.8f, nanShare.Run, precision: 5);
        Assert.Equal(1f, nanShare.Sprint, precision: 5);
    }

    [Fact]
    public void ReportedSpeed_Follow_guards_negative_or_non_finite_inputs()
    {
        Vector3D own = new(100, 50, -10);
        Vector3D p0 = new(0, 0, 0);
        Vector3D p1 = new(10, 5, 0);
        Vector3D p2 = new(20, 10, 0);

        Assert.Equal(own, ReportedSpeed.Follow(own, p0, p1, p2, step: -1, reach: 500));
        Assert.Equal(own, ReportedSpeed.Follow(own, p0, p1, p2, step: double.NaN, reach: 500));
        Assert.Equal(own, ReportedSpeed.Follow(own, p0, p1, p2, step: 1, reach: -10));
        Assert.Equal(own, ReportedSpeed.Follow(own, p0, p1, p2, step: 1, reach: double.NaN));
        Assert.Equal(own, ReportedSpeed.Follow(own, new Vector3D(double.NaN, 0, 0), p1, p2, step: 1, reach: 500));
        Assert.Equal(own, ReportedSpeed.Follow(own, p0, new Vector3D(0, double.PositiveInfinity, 0), p2, step: 1, reach: 500));
        Assert.Equal(own, ReportedSpeed.Follow(own, p0, p1, new Vector3D(double.NaN, 10, 0), step: 1, reach: 500));
    }
}
