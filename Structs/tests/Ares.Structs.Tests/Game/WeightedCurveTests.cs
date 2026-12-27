using Ares.Structs.Game.Movement;

namespace Ares.Structs.Tests.Game;

public sealed class WeightedCurveTests
{
    [Fact]
    public void Evaluates_single_key_as_constant()
    {
        WeightedCurveKey[] keys = [new(1f, 42f, 0f, 0f, 0f, 0f)];

        Assert.Equal(42, WeightedCurve.Evaluate(keys, 0), 6);
        Assert.Equal(42, WeightedCurve.Evaluate(keys, 1), 6);
        Assert.Equal(42, WeightedCurve.Evaluate(keys, 5), 6);
    }

    [Fact]
    public void Clamps_before_first_key_and_after_last_key()
    {
        WeightedCurveKey[] keys =
        [
            new(0f, 10f, 0f, 0f, 0f, 0f),
            new(2f, 20f, 0f, 0f, 0f, 0f),
        ];

        Assert.Equal(10, WeightedCurve.Evaluate(keys, -5), 6);
        Assert.Equal(10, WeightedCurve.Evaluate(keys, 0), 6);
        Assert.Equal(20, WeightedCurve.Evaluate(keys, 2), 6);
        Assert.Equal(20, WeightedCurve.Evaluate(keys, 10), 6);
    }

    [Fact]
    public void Linear_weighted_segment_interpolates_midpoint()
    {
        WeightedCurveKey[] keys =
        [
            new(0f, 0f, 0f, 0f, 1f, 0f),
            new(1f, 10f, 1f, 0f, 0f, 0f),
        ];

        Assert.Equal(5, WeightedCurve.Evaluate(keys, 0.5), 4);
    }

    [Fact]
    public void Selects_correct_segment_across_multiple_keys()
    {
        WeightedCurveKey[] keys =
        [
            new(0f, 0f, 0f, 0f, 0f, 0f),
            new(1f, 10f, 0f, 0f, 0f, 0f),
            new(3f, 30f, 0f, 0f, 0f, 0f),
        ];

        Assert.Equal(5, WeightedCurve.Evaluate(keys, 0.5), 4);
        Assert.Equal(10, WeightedCurve.Evaluate(keys, 1.0), 4);
        Assert.Equal(20, WeightedCurve.Evaluate(keys, 2.0), 4);
    }

    [Fact]
    public void Rejects_null_keys()
    {
        Assert.Throws<ArgumentNullException>(() => WeightedCurve.Evaluate(null!, 0));
    }
}
