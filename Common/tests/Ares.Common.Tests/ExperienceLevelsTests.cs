using Ares.Common.Game.Experience;

namespace Ares.Common.Tests;

public sealed class ExperienceLevelsTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(99, 0)]
    [InlineData(100, 1)]
    [InlineData(249, 1)]
    [InlineData(250, 2)]
    [InlineData(500, 3)]
    [InlineData(9999, 3)]
    public void At_maps_total_experience_to_expected_level(long experience, int expectedLevel)
    {
        ExperienceLevels levels = new([100, 250, 500]);

        Assert.Equal(expectedLevel, levels.At(experience));
    }
}
