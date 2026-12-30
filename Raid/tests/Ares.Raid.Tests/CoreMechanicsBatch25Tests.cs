using Ares.Raid.World.Movement;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for carried-movement, movement-modifier, and flow-state guards (no game data required).</summary>
public sealed class CoreMechanicsBatch25Tests
{
    [Fact]
    public void CarriedMovement_Of_clamps_slowdown_percent_to_valid_range()
    {
        CarriedMovement negative = CarriedMovement.Of(weight: 60, maximum: 50, slowdownPercent: -25);
        Assert.Equal(CarriedLoad.OverEncumbered, negative.Load);
        Assert.Equal(1f, negative.SpeedMultiplier, precision: 5);

        CarriedMovement over = CarriedMovement.Of(weight: 100, maximum: 50, slowdownPercent: 150);
        Assert.Equal(CarriedLoad.SuperHeavy, over.Load);
        Assert.Equal(0f, over.SpeedMultiplier, precision: 5);

        CarriedMovement normal = CarriedMovement.Of(weight: 50, maximum: 50, slowdownPercent: 20);
        Assert.Equal(CarriedLoad.OverEncumbered, normal.Load);
        Assert.Equal(0.8f, normal.SpeedMultiplier, precision: 5);
    }

    [Fact]
    public void MovementModifiers_guard_non_finite_multipliers_and_weights()
    {
        SpeedAttributes baseline = SpeedAttributes.Default;

        Assert.Equal(baseline, baseline.WithMaxSpeedMultiplier(float.NaN));
        Assert.Equal(baseline, baseline.WithMaxSpeedMultiplier(float.PositiveInfinity));
        Assert.Equal(0f, baseline.WithMaxSpeedMultiplier(-0.5f).MaxSpeed, precision: 5);
        Assert.Equal(baseline.MaxSpeed * 0.75f, baseline.WithMaxSpeedMultiplier(0.75f).MaxSpeed, precision: 5);

        Assert.Equal(CarriedLoad.Normal, MovementModifiers.Classify(float.NaN, 50));
        Assert.Equal(CarriedLoad.Normal, MovementModifiers.Classify(float.PositiveInfinity, 50));
        Assert.Equal(CarriedLoad.Normal, MovementModifiers.Classify(60, float.NegativeInfinity));
        Assert.Equal(CarriedLoad.Normal, MovementModifiers.Classify(60, float.NaN));
    }

    [Fact]
    public void FlowState_guards_non_finite_and_out_of_range_meter_values()
    {
        CharacterState nanState = new(0, default, false) { FlowMeter = double.NaN };
        Assert.Equal(0, FlowState.Drained(nanState));

        CharacterState infState = new(0, default, false) { FlowMeter = double.PositiveInfinity };
        Assert.Equal(0, FlowState.Drained(infState));

        CharacterState overState = new(0, default, false) { FlowMeter = 2.5 };
        double drainedFromOver = FlowState.Drained(overState);
        Assert.InRange(drainedFromOver, 0, 1);

        Assert.Equal(FlowStateParameters.ChainGain, FlowState.Chained(double.NaN), precision: 6);
        Assert.Equal(FlowStateParameters.ChainGain, FlowState.Chained(-0.5), precision: 6);
        Assert.Equal(1, FlowState.Chained(1.5), precision: 6);

        Assert.Equal(1, FlowState.CostMultiplier(double.NaN), precision: 6);
        Assert.Equal(1, FlowState.CostMultiplier(-1), precision: 6);
        Assert.Equal(FlowStateParameters.StaminaCostMultiplierAtMaximum, FlowState.CostMultiplier(2), precision: 6);

        Assert.Equal(1, FlowState.SpeedMultiplier(double.NaN), precision: 6);
        Assert.Equal(1, FlowState.SpeedMultiplier(-1), precision: 6);
        Assert.Equal(FlowStateParameters.SpeedMultiplierAtMaximum, FlowState.SpeedMultiplier(2), precision: 6);
    }
}
