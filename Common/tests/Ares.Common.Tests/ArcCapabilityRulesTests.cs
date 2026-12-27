using Ares.Common.Game.Enemies;

namespace Ares.Common.Tests;

public sealed class ArcCapabilityRulesTests
{
    [Fact]
    public void Works_rejects_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => ArcCapabilityRules.Works(null!, 0.5, [1.0]));
        Assert.Throws<ArgumentNullException>(() => ArcCapabilityRules.Works([0], 0.5, null!));
    }

    [Fact]
    public void Works_floors_required_intact_count_and_requires_at_least_one()
    {
        // 3 * 0.5 = 1.5 -> floor is 1, so 1 unbroken part is enough.
        Assert.True(ArcCapabilityRules.Works([0, 1, 2], 0.5, [0.1, 0, 0]));
        Assert.False(ArcCapabilityRules.Works([0, 1, 2], 0.5, [0, 0, 0]));

        // Zero share still requires at least one unbroken part.
        Assert.True(ArcCapabilityRules.Works([0, 1], 0, [0, 0.01]));
        Assert.False(ArcCapabilityRules.Works([0, 1], 0, [0, 0]));
    }

    [Fact]
    public void Works_ignores_damage_that_leaves_part_above_zero_and_uses_part_ids()
    {
        double[] health = [0, 50, 0.5, 100];

        Assert.True(ArcCapabilityRules.Works([1, 2, 3], 1.0, health));
        Assert.False(ArcCapabilityRules.Works([0, 1, 2], 1.0, health));
        Assert.True(ArcCapabilityRules.Works([0, 1, 2], 0.7, health));
        Assert.False(ArcCapabilityRules.Works([0, 1, 2], 1.0, health));
    }
}
