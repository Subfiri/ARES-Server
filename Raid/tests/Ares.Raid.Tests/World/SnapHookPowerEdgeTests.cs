using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>
/// Deterministic unit tests for <see cref="SnapHookPower"/> non-finite and negative input guards.
/// Does not depend on <c>TestGameData.Raid</c> or <c>C_HeavyDrone_Laser</c>.
/// </summary>
public sealed class SnapHookPowerEdgeTests
{
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0.0)]
    [InlineData(-10.0)]
    public void Consume_ignores_non_positive_and_non_finite_amounts(double amount)
    {
        GameDataSet synthetic = new SyntheticGameData().Build();
        SnapHookPower power = new(synthetic);
        double initial = power.Power;

        Assert.False(power.Consume(amount, 1));
        Assert.Equal(initial, power.Power, precision: 9);
        Assert.True(double.IsFinite(power.Power));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0.0)]
    [InlineData(-10.0)]
    public void Spend_ignores_non_positive_and_non_finite_costs(double cost)
    {
        GameDataSet synthetic = new SyntheticGameData().Build();
        SnapHookPower power = new(synthetic);
        double initial = power.Power;

        power.Spend(cost, 1);

        Assert.Equal(initial, power.Power, precision: 9);
        Assert.True(double.IsFinite(power.Power));
    }

    [Fact]
    public void Spend_clamps_to_zero_and_drain_ignores_non_finite_values()
    {
        GameDataSet synthetic = new SyntheticGameData().Build();
        SnapHookPower power = new(synthetic);

        power.Drain = double.NaN;
        power.Recharge(1);
        Assert.Equal(SnapHookParameters.PowerMaximum, power.Power, precision: 9);

        power.Spend(SnapHookParameters.PowerMaximum * 5, 2);
        Assert.Equal(0.0, power.Power, precision: 9);
        Assert.Equal(0UL, power.FieldValue(2));
    }
}
