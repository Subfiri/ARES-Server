using Ares.Raid.World.Enemies.Movement;

namespace Ares.Raid.Tests.World;

public sealed class ArcPidTests
{
    [Fact]
    public void Update_combines_proportional_initial_integral_and_derivative_terms()
    {
        ArcPidGains gains = new(Proportional: 2, Integral: 3, Derivative: 4, MinOutput: -100, MaxOutput: 100, InitialIntegral: 5, IntegralGainScalar: 0.5);
        ArcPid pid = new(gains);

        // First step: error = 10, integral used = 5, previousError = 0, delta = 2
        // output = 10*2 + 5*3 + ((10 - 0)/2)*4 = 20 + 15 + 20 = 55
        // new integral = 5 + 10*0.5*2 = 15
        Assert.Equal(55, pid.Update(current: 0, target: 10, deltaSeconds: 2), precision: 9);

        // Second step: error = 6, integral used = 15, previousError = 10, delta = 2
        // output = 6*2 + 15*3 + ((6 - 10)/2)*4 = 12 + 45 - 8 = 49
        Assert.Equal(49, pid.Update(current: 4, target: 10, deltaSeconds: 2), precision: 9);
    }

    [Fact]
    public void Update_clamps_output_and_accumulated_integral_to_bounds()
    {
        ArcPidGains gains = new(Proportional: 1, Integral: 1, Derivative: 0, MinOutput: -10, MaxOutput: 10, InitialIntegral: 0, IntegralGainScalar: 1);
        ArcPid pid = new(gains);

        Assert.Equal(10, pid.Update(current: 0, target: 50), precision: 9);
        // Integral was clamped to 10; with error = -1, output = -1 + 10 = 9.
        Assert.Equal(9, pid.Update(current: 1, target: 0), precision: 9);

        // Large negative error clamps output to -10 and integral to -10.
        Assert.Equal(-10, pid.Update(current: 50, target: 0), precision: 9);
        // With error = 1 and integral = -10, output = 1 - 10 = -9.
        Assert.Equal(-9, pid.Update(current: 0, target: 1), precision: 9);
    }
}
