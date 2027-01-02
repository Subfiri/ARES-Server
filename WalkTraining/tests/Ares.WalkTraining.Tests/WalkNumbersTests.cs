using Ares.WalkTraining.Measuring;

namespace Ares.WalkTraining.Tests;

/// <summary>The numbers about a walk, of walks whose numbers are known.</summary>
public sealed class WalkNumbersTests
{
    [Theory]
    [InlineData(0.8)]
    [InlineData(1.4)]
    [InlineData(2.1)]
    public void The_step_cycle_is_found(double cycle)
    {
        Assert.Equal(cycle, Number(new MadeUpGait { Cycle = cycle }, "step cycle"), 0.01);
        Assert.InRange(Number(new MadeUpGait { Cycle = cycle }, "evenness of the cycle"), 0.99, 1);
    }

    [Fact]
    public void A_movement_twice_in_a_cycle_does_not_halve_it_and_noise_makes_it_less_even()
    {
        Random random = new(1);
        double[] times = [.. Enumerable.Range(0, 180).Select(static moment => moment * MadeUpGait.StepSeconds)];
        double[] twice = [.. times.Select(static time => Math.Sin(2 * Math.PI * time / 1.3) + Math.Sin(4 * Math.PI * time / 1.3))];
        double[] noisy = [.. twice.Select(value => value + (2 * random.NextDouble()) - 1)];

        Assert.Equal(1.3, StepCycle.Find([twice], MadeUpGait.StepSeconds).Seconds, 0.02);
        StepCycle cycle = StepCycle.Find([noisy], MadeUpGait.StepSeconds);
        Assert.Equal(1.3, cycle.Seconds, 0.05);
        Assert.InRange(cycle.Regular, 0.6, 0.9);
    }

    [Fact]
    public void Nothing_that_moves_has_no_cycle() => Assert.Equal(default, StepCycle.Find([new double[180], new double[180]], MadeUpGait.StepSeconds));

    [Fact]
    public void The_order_of_the_feet_is_when_each_steps_after_the_first()
    {
        MadeUpGait gait = new() { Offsets = [0.3, 0.8, 0.35, 0.25] };

        Assert.Equal(0.5, Number(gait, "leg 1 steps after leg 0"), 0.01);
        Assert.Equal(0.05, Number(gait, "leg 2 steps after leg 0"), 0.01);
        Assert.Equal(0.95, Number(gait, "leg 3 steps after leg 0"), 0.01);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.7)]
    public void A_foot_stands_for_its_share_of_the_cycle(double share)
    {
        MadeUpGait gait = new() { Standing = share };

        Assert.Equal(share, Number(gait, "leg 1 foot stands"), 0.03);
        Assert.Equal(4 * share, Number(gait, "feet that stand"), 0.1);
    }

    [Fact]
    public void Two_legs_at_a_time_are_half_the_feet() =>
        Assert.InRange(Number(new MadeUpGait { Standing = 0.5, Offsets = [0, 0.5, 0.5, 0] }, "exactly half the feet stand"), 0.95, 1);

    [Fact]
    public void Lifting_and_sliding_feet_show()
    {
        Assert.Equal(40, Number(new MadeUpGait(), "leg 0 foot lifts"), 2.0);

        // Only what it does on the ground counts, not how fast it swings.
        Assert.Equal(0, Number(new MadeUpGait(), "leg 0 foot slides"), 0.01);
        Assert.Equal(50, Number(new MadeUpGait { Slide = 50 }, "leg 0 foot slides"), 0.01);

        // One that is never lifted goes as fast as the body on average.
        Assert.Equal(300, Number(new MadeUpGait { Lift = 0 }, "leg 0 foot slides"), 15.0);
    }

    [Fact]
    public void Strides_go_from_landing_to_landing_and_reach_ahead_of_the_hip_and_behind_it()
    {
        // Its first foot lands below the hip, 300 x 1.4 = 420 centimetres after it did before, and stands for 0.6 of that.
        Assert.Equal(420, Number(new MadeUpGait(), "leg 0 foot strides"), 10.0);
        Assert.Equal(0, Number(new MadeUpGait(), "leg 0 foot lands ahead of its hip"), 12.0);
        Assert.Equal(252, Number(new MadeUpGait(), "leg 0 foot leaves behind its hip"), 12.0);

        // Twice as many steps are half as long at the same speed.
        Assert.Equal(210, Number(new MadeUpGait { Cycle = 0.7 }, "leg 0 foot strides"), 10.0);
        Assert.Equal(0, Number(new MadeUpGait { Speed = 20 }, "leg 0 foot strides"));
    }

    [Fact]
    public void Speed_height_tilt_and_work_are_those_of_the_body()
    {
        MadeUpGait gait = new();

        Assert.Equal(300, Number(gait, "speed"), 0.1);
        Assert.Equal(150, Number(gait, "body over its lowest foot"), 0.5);
        Assert.Equal(5 / Math.Sqrt(2), Number(gait, "body over its lowest foot, up and down"), 0.1);
        Assert.Equal(5 / Math.Sqrt(2) * 2 * Math.PI / 1.4, Number(gait, "speed upward"), 0.3);
        Assert.Equal(5, Number(gait, "tilt"), 0.01);

        // It climbs 10 centimetres in each cycle of 420.
        Assert.Equal(10.0 / 420, Number(gait, "work for its weight and way"), 0.001);
        Assert.Equal(0, Number(gait, "stuck"));
        Assert.Equal(1, Number(gait with { Speed = 20 }, "stuck"));
    }

    [Fact]
    public void Joints_are_measured_by_how_far_and_how_fast_they_turn()
    {
        MadeUpGait gait = new();
        const double Rate = 2 * Math.PI / 1.4;

        // 40 degrees to each side: nine tenths of the time it is within 39.5 of them.
        Assert.Equal(79, Number(gait, "leg 2 knee range"), 0.5);
        Assert.Equal(0, Number(gait, "leg 2 knee middle"), 1.0);
        Assert.Equal(40 * Rate / Math.Sqrt(2), Number(gait, "leg 2 knee speed"), 2.0);
        Assert.Equal(40 * Math.Pow(Rate, 3) / Math.Sqrt(2), Number(gait, "leg 2 knee jerk"), 60.0);
    }

    // Of a whole number of cycles, as good as: 42 seconds.
    private static double Number(MadeUpGait gait, string name) => WalkNumbers.Of(gait.Walk(42)).Single(number => number.Key.Name == name).Value;
}
