using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Focused unit tests for <see cref="ArcJumpPlan"/>.</summary>
public sealed class ArcJumpPlanTests
{
    [Fact]
    public void Onto_computes_velocity_that_reaches_top_at_rise_seconds()
    {
        ArcJump jump = MakeJump(heightAboveTarget: 400, targetOffset: 100, airtimeSeconds: 1.5);
        Double3 from = new(0, 0, 100);
        Double3 target = new(1000, 0, 0);

        ArcJumpPlan plan = Assert.NotNull(ArcJumpPlan.Onto(jump, from, target, default));

        Assert.Equal(1.5, plan.RiseSeconds, 6);
        Assert.Equal(jump.FallFactor, plan.FallFactor);
        Assert.Equal(new Double3(1000, 0, 0), plan.Landing);
        Assert.Equal(new Double3(900, 0, 400), plan.Top);

        Double3 reached = from + (plan.Velocity * plan.RiseSeconds) + (ArcHoverMath.Up * (0.5 * ArcHoverTuning.GravityZ * plan.RiseSeconds * plan.RiseSeconds));
        Assert.Equal(plan.Top.X, reached.X, 4);
        Assert.Equal(plan.Top.Y, reached.Y, 4);
        Assert.Equal(plan.Top.Z, reached.Z, 4);
    }

    [Fact]
    public void Onto_applies_behind_offset_and_leads_moving_target()
    {
        ArcJump jump = MakeJump(
            heightAboveTarget: 300,
            targetOffset: 50,
            airtimeSeconds: 1.0,
            behindOffset: 200,
            prediction: 0.5);
        Double3 from = new(0, 0, 0);
        Double3 target = new(1000, 0, 0);
        Double3 velocity = new(0, 400, 0);

        ArcJumpPlan plan = Assert.NotNull(ArcJumpPlan.Onto(jump, from, target, velocity));

        // Behind offset pushes landing +200 along +X; target speed (400) is clamped to ArcJumpDefaults.TargetSpeed (300),
        // so prediction shifts both top and landing by 0.5 * 300 = +150 along +Y.
        Assert.Equal(1200, plan.Landing.X, 4);
        Assert.Equal(150, plan.Landing.Y, 4);
        Assert.Equal(1150, plan.Top.X, 4);
        Assert.Equal(150, plan.Top.Y, 4);
        Assert.Equal(300, plan.Top.Z, 4);
    }

    [Fact]
    public void Onto_returns_null_when_required_speed_exceeds_limit()
    {
        ArcJump jump = MakeJump(maxLaunchSpeed: 500, airtimeSeconds: 1.0);

        Assert.Null(ArcJumpPlan.Onto(jump, default, new Double3(2000, 0, 0), default));
    }

    [Fact]
    public void Onto_returns_null_when_required_angle_exceeds_limit()
    {
        ArcJump jump = MakeJump(heightAboveTarget: 1500, targetOffset: 0, maxLaunchAngle: 30, maxLaunchSpeed: 10000, airtimeSeconds: 1.0);

        Assert.Null(ArcJumpPlan.Onto(jump, default, new Double3(100, 0, 0), default));
    }

    [Fact]
    public void Over_sets_top_equal_to_landing_and_fits_without_collision()
    {
        ArcJump jump = MakeJump(airtimeSeconds: 1.2);
        Double3 from = new(0, 0, 0);
        Double3 top = new(600, 0, 500);

        ArcJumpPlan plan = Assert.NotNull(ArcJumpPlan.Over(jump, from, top));

        Assert.Equal(top, plan.Top);
        Assert.Equal(top, plan.Landing);
        Assert.Equal(1.2, plan.RiseSeconds, 6);
        Assert.True(plan.Fits(collision: null, from, height: 100));
    }

    private static ArcJump MakeJump(
        double heightAboveTarget = ArcJumpDefaults.HeightAboveTarget,
        double targetOffset = 0,
        double behindOffset = 0,
        double maxLaunchAngle = ArcJumpDefaults.MaxLaunchAngle,
        double maxLaunchSpeed = ArcJumpDefaults.MaxLaunchSpeed,
        double airtimeSeconds = ArcJumpDefaults.AirtimeSeconds,
        double prediction = 0) =>
        new(
            CapabilityId: 1,
            Name: "TestJump",
            PartIds: [],
            RequiredIntactness: 0,
            StateMachineClass: "TestSM",
            WindUpSeconds: 0.2,
            ReadySeconds: 0.1,
            WindDownSeconds: 0.2,
            AbilityClass: "TestAbility",
            Frees: false,
            HeightAboveTarget: heightAboveTarget,
            TargetOffset: targetOffset,
            BehindOffset: behindOffset == 0 ? [] : Curve(behindOffset),
            MaxLaunchAngle: maxLaunchAngle,
            MaxLaunchSpeed: maxLaunchSpeed,
            Airtime: Curve(airtimeSeconds),
            Prediction: prediction == 0 ? [] : Curve(prediction),
            FallFactor: 2.0,
            Contacts: 1,
            HitEffects: [],
            Damage: [],
            Area: new BlastArea("Test", 300, [], false));

    private static FloatCurveKey[] Curve(double value) => [new(0, (float)value, CurveInterpolation.Constant, 0, 0)];
}
