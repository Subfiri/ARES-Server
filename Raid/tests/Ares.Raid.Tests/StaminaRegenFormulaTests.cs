using Ares.Raid.World.Movement;

namespace Ares.Raid.Tests;

/// <summary>Tests for <see cref="StaminaRegenFormula"/> multiplier ordering and clamping.</summary>
public sealed class StaminaRegenFormulaTests
{
    [Fact]
    public void Combines_crouch_bonus_encumbrance_and_injury_multiplicatively()
    {
        StaminaRegenInputs inputs = new(
            BaseRate: 10.0,
            CrouchSkillBonus: 0.5,
            IsCrouching: true,
            EncumbranceMultiplier: 0.8,
            InjuryMultiplier: 0.5);

        Assert.Equal(6.0, StaminaRegenFormula.EffectiveRate(inputs), precision: 6);
    }

    [Fact]
    public void Clamps_only_after_all_multipliers_are_applied()
    {
        // Base * crouch (10 * 1.5 = 15) exceeds MaxRate (12), but after encumbrance (0.8) and injury (0.5)
        // the true combined rate is 6.0 (not 12 * 0.8 * 0.5 = 4.8).
        StaminaRegenInputs inputs = new(
            BaseRate: 10.0,
            CrouchSkillBonus: 0.5,
            IsCrouching: true,
            EncumbranceMultiplier: 0.8,
            InjuryMultiplier: 0.5,
            MaxRate: 12.0);

        Assert.Equal(6.0, StaminaRegenFormula.EffectiveRate(inputs), precision: 6);
    }

    [Fact]
    public void Ignores_crouch_bonus_when_standing_and_sanitizes_negative_or_nan_values()
    {
        StaminaRegenInputs standing = new(10.0, CrouchSkillBonus: 0.5, IsCrouching: false, EncumbranceMultiplier: 1.0, InjuryMultiplier: 1.0);
        Assert.Equal(10.0, StaminaRegenFormula.EffectiveRate(standing), precision: 6);

        StaminaRegenInputs bad = new(10.0, CrouchSkillBonus: double.NaN, IsCrouching: true, EncumbranceMultiplier: -1.0, InjuryMultiplier: 1.0);
        Assert.Equal(0.0, StaminaRegenFormula.EffectiveRate(bad), precision: 6);
    }

    [Fact]
    public void Apply_regen_clamps_to_max_stamina()
    {
        StaminaRegenInputs inputs = new(10.0, CrouchSkillBonus: 0.25, IsCrouching: true, EncumbranceMultiplier: 1.0, InjuryMultiplier: 1.0);

        Assert.Equal(100.0, StaminaRegenFormula.ApplyRegen(95.0, 100.0, 2.0, inputs), precision: 6);
    }
}
