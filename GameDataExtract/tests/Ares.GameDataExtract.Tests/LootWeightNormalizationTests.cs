using Ares.GameDataExtract.Loot;

namespace Ares.GameDataExtract.Tests;

/// <summary>Tests for <see cref="LootTableReader.NormalizeWeights"/> edge cases.</summary>
public sealed class LootWeightNormalizationTests
{
    [Fact]
    public void Positive_weights_normalize_to_sum_of_one()
    {
        double[] normalized = LootTableReader.NormalizeWeights([1.0, 3.0, 6.0]);

        Assert.Equal([0.1, 0.3, 0.6], normalized);
        Assert.Equal(1.0, normalized.Sum(), precision: 10);
    }

    [Fact]
    public void All_zero_weights_fall_back_to_uniform_distribution_without_nan()
    {
        double[] normalized = LootTableReader.NormalizeWeights([0.0, 0.0, 0.0, 0.0]);

        Assert.Equal([0.25, 0.25, 0.25, 0.25], normalized);
        Assert.All(normalized, static value => Assert.True(double.IsFinite(value)));
        Assert.Equal(1.0, normalized.Sum(), precision: 10);
    }

    [Fact]
    public void Empty_weights_return_empty_array()
    {
        double[] normalized = LootTableReader.NormalizeWeights([]);

        Assert.Empty(normalized);
    }

    [Fact]
    public void Negative_and_non_finite_weights_are_sanitized_to_zero()
    {
        double[] normalized = LootTableReader.NormalizeWeights([-5.0, double.NaN, double.PositiveInfinity, 2.0, 2.0]);

        Assert.Equal([0.0, 0.0, 0.0, 0.5, 0.5], normalized);
        Assert.All(normalized, static value => Assert.True(double.IsFinite(value)));
    }
}
