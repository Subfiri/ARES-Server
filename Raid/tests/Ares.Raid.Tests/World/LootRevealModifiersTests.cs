using Ares.Raid.World.Players;

namespace Ares.Raid.Tests.World;

/// <summary>Defaults, custom values, and value equality for <see cref="LootRevealModifiers"/>.</summary>
public sealed class LootRevealModifiersTests
{
    [Fact]
    public void Defaults_leave_duration_and_volume_unchanged_with_no_double_reveal()
    {
        LootRevealModifiers defaults = new();

        Assert.Equal(1, defaults.DurationMultiplier);
        Assert.Equal(0, defaults.DoubleRevealChance);
        Assert.Equal(1, defaults.Volume);
    }

    [Fact]
    public void Custom_values_and_with_expressions_preserve_other_fields()
    {
        LootRevealModifiers initial = new(DurationMultiplier: 0.75, DoubleRevealChance: 0.25, Volume: 0.5);
        LootRevealModifiers quieter = initial with { Volume = 0.2 };

        Assert.Equal(0.75, quieter.DurationMultiplier);
        Assert.Equal(0.25, quieter.DoubleRevealChance);
        Assert.Equal(0.2, quieter.Volume);
        Assert.NotEqual(initial, quieter);
    }

    [Fact]
    public void Identical_modifiers_are_equal()
    {
        LootRevealModifiers first = new(0.8, 0.5, 0.6);
        LootRevealModifiers second = new(DurationMultiplier: 0.8, DoubleRevealChance: 0.5, Volume: 0.6);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }
}
