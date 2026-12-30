using Ares.Common.Game.Inventory;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Tests;

public sealed class WeaponModifierSumTests
{
    [Fact]
    public void Empty_modifiers_preserve_authored_values_and_defaults()
    {
        WeaponModifierSum sum = new([]);

        Assert.Null(sum.FiringMode);
        Assert.Null(sum.BlocksSprint);
        Assert.Equal(0, sum.AiNoise);
        Assert.Equal(25, sum.Apply(WeaponStat.PhysicalDamage, 25));
    }

    [Fact]
    public void Combines_add_addmultiply_and_multiply_and_tracks_last_overrides()
    {
        WeaponModifiers first = new(
            new Dictionary<WeaponStat, WeaponStatModifier>
            {
                [WeaponStat.PhysicalDamage] = new(Add: 5, AddMultiply: 1.1, Multiply: 1.5),
            },
            FiringMode.Burst,
            BlocksSprint: true,
            AiNoise: -10);
        WeaponModifiers second = new(
            new Dictionary<WeaponStat, WeaponStatModifier>
            {
                [WeaponStat.PhysicalDamage] = new(Add: 3, AddMultiply: 1.2, Multiply: 2.0),
            },
            FiringMode: null,
            BlocksSprint: false,
            AiNoise: 4);

        WeaponModifierSum sum = new([first, second]);

        // ((10 + 5 + 3) * (1 + 0.1 + 0.2) * (1.5 * 2.0)) in single precision.
        const float Expected = (10f + 5f + 3f) * (1f + (1.1f - 1f) + (1.2f - 1f)) * (1.5f * 2.0f);
        Assert.Equal(Expected, sum.Apply(WeaponStat.PhysicalDamage, 10), 5);
        Assert.Equal(30, sum.Apply(WeaponStat.ClipSize, 30));
        Assert.Equal(FiringMode.Burst, sum.FiringMode);
        Assert.False(sum.BlocksSprint);
        Assert.Equal(-6, sum.AiNoise, 6);
    }

    [Fact]
    public void Null_modifier_entry_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new WeaponModifierSum([null!]));
    }
}
