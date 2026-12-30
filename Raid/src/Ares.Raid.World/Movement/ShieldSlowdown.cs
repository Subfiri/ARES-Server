using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Movement;

/// <summary>What the shield a character wears does to its speed.</summary>
/// <param name="Run">What the shield multiplies <c>RunSpeedModifier</c> by.</param>
/// <param name="Sprint">What the shield multiplies <c>SprintSpeedModifier</c> by.</param>
public readonly record struct ShieldSlowdown(float Run, float Sprint)
{
    /// <summary>No shield, or one that slows nobody.</summary>
    public static ShieldSlowdown None { get; } = new(1, 1);

    /// <summary>The effect of a worn shield; a broken one is still worn.</summary>
    /// <param name="shield">The shield's type; null without a shield.</param>
    /// <param name="share">The share of the slowdown the character feels, from 0 to 1.</param>
    /// <returns>The effect.</returns>
    public static ShieldSlowdown Of(ShieldDefinition? shield, double share = 1)
    {
        double clampedShare = double.IsFinite(share) ? Math.Clamp(share, 0, 1) : 1;
        return shield is null ? None : new ShieldSlowdown(Felt(shield.RunSpeedMultiplier), Felt(shield.SprintSpeedMultiplier));

        float Felt(double multiplier) => double.IsFinite(multiplier) ? (float)(1 - ((1 - multiplier) * clampedShare)) : 1f;
    }

    /// <summary>The speed attributes of a character with this shield.</summary>
    /// <param name="attributes">The attributes without it.</param>
    /// <returns>The attributes.</returns>
    public SpeedAttributes Slow(SpeedAttributes attributes) => attributes with { Run = attributes.Run * Run, Sprint = attributes.Sprint * Sprint };
}
