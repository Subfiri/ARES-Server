namespace Ares.Raid.World.Movement;

/// <summary>Inputs to the combined stamina regeneration stat formula.</summary>
/// <param name="BaseRate">Base stamina recharge rate in stamina per second.</param>
/// <param name="CrouchSkillBonus">Additive bonus fraction while crouching (for example, <c>0.25</c> for +25%).</param>
/// <param name="IsCrouching">Whether the player is currently crouched.</param>
/// <param name="EncumbranceMultiplier">Multiplier from carried load/encumbrance (for example, <c>0.8</c>).</param>
/// <param name="InjuryMultiplier">Multiplier from injury/exhaustion debuffs (for example, <c>0.5</c>).</param>
/// <param name="MaxRate">Optional ceiling applied once after all multipliers are combined.</param>
public readonly record struct StaminaRegenInputs(
    double BaseRate,
    double CrouchSkillBonus,
    bool IsCrouching,
    double EncumbranceMultiplier,
    double InjuryMultiplier,
    double MaxRate = double.PositiveInfinity);

/// <summary>
/// Combines crouch regeneration skill bonuses with encumbrance and injury multipliers in a single pass
/// before clamping, preventing premature ceiling clamping bugs.
/// </summary>
public static class StaminaRegenFormula
{
    /// <summary>Computes the effective stamina regeneration rate (stamina per second).</summary>
    public static double EffectiveRate(StaminaRegenInputs inputs)
    {
        double baseRate = SanitizeNonNegative(inputs.BaseRate);
        double crouchBonus = inputs.IsCrouching ? SanitizeNonNegative(inputs.CrouchSkillBonus) : 0.0;
        double encumbrance = SanitizeNonNegative(inputs.EncumbranceMultiplier);
        double injury = SanitizeNonNegative(inputs.InjuryMultiplier);

        double combined = baseRate * (1.0 + crouchBonus) * encumbrance * injury;
        if (!double.IsFinite(combined) || combined <= 0.0)
        {
            return 0.0;
        }

        return double.IsFinite(inputs.MaxRate) && inputs.MaxRate >= 0.0
            ? Math.Min(combined, inputs.MaxRate)
            : combined;
    }

    /// <summary>Advances <paramref name="currentStamina"/> by <paramref name="deltaSeconds"/> using <paramref name="inputs"/>.</summary>
    public static double ApplyRegen(double currentStamina, double maxStamina, double deltaSeconds, StaminaRegenInputs inputs)
    {
        double cap = SanitizeNonNegative(maxStamina);
        double current = Math.Clamp(SanitizeNonNegative(currentStamina), 0.0, cap);
        double dt = SanitizeNonNegative(deltaSeconds);

        return Math.Clamp(current + (EffectiveRate(inputs) * dt), 0.0, cap);
    }

    private static double SanitizeNonNegative(double value) =>
        double.IsFinite(value) && value > 0.0 ? value : 0.0;
}
