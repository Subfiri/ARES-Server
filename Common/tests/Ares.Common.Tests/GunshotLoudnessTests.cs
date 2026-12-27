using Ares.Common.Game.Enemies;
using Ares.Structs.Game;

namespace Ares.Common.Tests;

public sealed class GunshotLoudnessTests
{
    [Fact]
    public void Known_tags_scale_relative_to_ordinary_medium_range()
    {
        Assert.Equal(GunshotLoudness.Ordinary, GunshotLoudness.Reach(GameNames.GunshotTags.Medium, 0), 6);
        Assert.Equal(6300d / 25000d, GunshotLoudness.Reach(GameNames.GunshotTags.Muffled, 0), 6);
        Assert.Equal(20000d / 25000d, GunshotLoudness.Reach(GameNames.GunshotTags.Light, 0), 6);
        Assert.Equal(31500d / 25000d, GunshotLoudness.Reach(GameNames.GunshotTags.Heavy, 0), 6);
    }

    [Fact]
    public void Unknown_tag_falls_back_to_ordinary()
    {
        Assert.Equal(GunshotLoudness.Ordinary, GunshotLoudness.Reach("Gunshot.Unknown", 0), 6);
        Assert.Equal(0.1, GunshotLoudness.Reach("Gunshot.Unknown", -30), 6);
    }

    [Theory]
    [InlineData(-30, 0.1)]
    [InlineData(0, 1.0)]
    [InlineData(30, 10.0)]
    public void Decibels_scale_by_thirty_decibels_per_decade(double decibels, double expectedFactor)
    {
        double reach = GunshotLoudness.Reach(GameNames.GunshotTags.Medium, decibels);
        Assert.Equal(expectedFactor, reach, 6);
    }
}
