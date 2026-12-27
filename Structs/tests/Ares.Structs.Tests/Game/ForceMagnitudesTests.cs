using Ares.Structs.Game.Physics;

namespace Ares.Structs.Tests.Game;

public sealed class ForceMagnitudesTests
{
    [Fact]
    public void Fixed_lists_classes_in_ascending_order()
    {
        Assert.Equal(
            [ForceMagnitude.VerySmall, ForceMagnitude.Small, ForceMagnitude.Medium, ForceMagnitude.Heavy, ForceMagnitude.VeryHeavy],
            ForceMagnitudes.Fixed);
    }

    [Theory]
    [InlineData(ForceMagnitude.VerySmall, 10000, 100)]
    [InlineData(ForceMagnitude.Small, 40000, 300)]
    [InlineData(ForceMagnitude.Medium, 160000, 800)]
    [InlineData(ForceMagnitude.Heavy, 320000, 1200)]
    [InlineData(ForceMagnitude.VeryHeavy, 800000, 1600)]
    [InlineData(ForceMagnitude.Custom, 0, 0)]
    [InlineData(ForceMagnitude.None, 0, 0)]
    public void Force_and_radius_match_spec(ForceMagnitude magnitude, double expectedForce, double expectedRadius)
    {
        Assert.Equal(expectedForce, ForceMagnitudes.Force(magnitude));
        Assert.Equal(expectedRadius, ForceMagnitudes.Radius(magnitude));
    }
}
