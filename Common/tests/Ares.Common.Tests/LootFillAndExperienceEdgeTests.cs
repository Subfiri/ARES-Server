using System.Collections.Immutable;
using Ares.Common.Game.Experience;
using Ares.Common.Game.Loot;

namespace Ares.Common.Tests;

/// <summary>
/// Fast deterministic unit tests for LootFill non-finite multiplier/weight guards, LootTags hierarchy matching,
/// LootRule precedence, and ExperienceLevels boundary lookups. Runs without MongoDB or ARES_GAMEDATA_DIR.
/// </summary>
public sealed class LootFillAndExperienceEdgeTests
{
    [Fact]
    public void Loot_fill_handles_positive_infinity_multiplier_and_non_finite_weights()
    {
        LootFill fill = new(new Dictionary<int, double>
        {
            [0] = 1.0,
            [1] = 2.0,
            [3] = 4.0,
            [4] = double.PositiveInfinity,
            [5] = double.NaN,
        });

        (int Count, double Weight)[] infinite = fill.InArea(sockets: 2, areaMultiplier: double.PositiveInfinity);
        Assert.Equal([(0, 0.0), (1, 0.0), (2, 4.0)], infinite);
        Assert.Equal(2, fill.Draw(sockets: 2, new Random(1), areaMultiplier: double.PositiveInfinity));

        (int Count, double Weight)[] zero = fill.InArea(sockets: 3, areaMultiplier: 0);
        Assert.Equal([(0, 1.0), (1, 0.0), (3, 0.0)], zero);
        Assert.Equal(0, fill.Draw(sockets: 3, new Random(1), areaMultiplier: 0));

        (int Count, double Weight)[] nanArea = fill.InArea(sockets: 3, areaMultiplier: double.NaN);
        Assert.Equal([(0, 1.0), (1, 0.0), (3, 0.0)], nanArea);

        Assert.Equal(0, fill.Draw(sockets: 0, new Random(1), areaMultiplier: 1.0));
    }

    [Fact]
    public void Loot_fill_negative_sockets_clamps_counts_to_zero()
    {
        LootFill fill = new(new Dictionary<int, double> { [1] = 1.0, [2] = 2.0 });
        (int Count, double Weight)[] entries = fill.InArea(sockets: -5, areaMultiplier: 2.0);
        Assert.All(entries, entry => Assert.Equal(0, entry.Count));
        Assert.Equal(0, fill.Draw(sockets: -5, new Random(7), areaMultiplier: 2.0));
    }

    [Fact]
    public void Loot_tags_is_tag_or_below_checks_case_and_segment_boundaries()
    {
        Assert.True(LootTags.IsTagOrBelow("Socket.Loot.Crate", "Socket.Loot.Crate"));
        Assert.True(LootTags.IsTagOrBelow("socket.loot.crate.military", "Socket.Loot.Crate"));
        Assert.False(LootTags.IsTagOrBelow("Socket.Loot.Crates", "Socket.Loot.Crate"));
        Assert.False(LootTags.IsTagOrBelow("Socket.Loot", "Socket.Loot.Crate"));
        Assert.Throws<ArgumentNullException>(() => LootTags.IsTagOrBelow(null!, "Socket.Loot"));
        Assert.Throws<ArgumentNullException>(() => LootTags.IsTagOrBelow("Socket.Loot", null!));
    }

    [Fact]
    public void Loot_rules_apply_last_matching_rule_per_setting()
    {
        LootRules rules = new([
            new LootRule("catch-all", [], new HashSet<string>(), SpawnChance: 0.25, Loot: null, RevealDelaySeconds: 2.0),
            new LootRule("tag-override", ["Socket.Loot.Crate"], new HashSet<string>(), SpawnChance: 0.9, Loot: null),
            new LootRule("id-override", [], new HashSet<string>(StringComparer.Ordinal) { "cell/actor" }, SpawnChance: null, Loot: null, RevealDelaySeconds: 0.5),
        ]);

        Assert.Equal(0.9, rules.SpawnChance("cell/actor", ["Socket.Loot.Crate.Weapon"]));
        Assert.Equal(0.5, rules.RevealDelaySeconds("cell/actor", ["Socket.Loot.Crate.Weapon"]));
        Assert.Equal(0.25, rules.SpawnChance("other/actor", ["Socket.Loot.Locker"]));
        Assert.Equal(2.0, rules.RevealDelaySeconds("other/actor", ["Socket.Loot.Locker"]));
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(0, 0)]
    [InlineData(99, 0)]
    [InlineData(100, 1)]
    [InlineData(299, 1)]
    [InlineData(300, 2)]
    [InlineData(600, 3)]
    [InlineData(long.MaxValue, 3)]
    public void Experience_levels_at_handles_boundaries_and_extremes(long xp, int expectedLevel)
    {
        ExperienceLevels levels = new(ImmutableArray.Create<long>(100, 300, 600));
        Assert.Equal(expectedLevel, levels.At(xp));
    }
}
