using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Inventory;

/// <summary>What one projectile of a gun does to what it hits, with the gun's modifiers.</summary>
/// <param name="Damage">The firearm's damage, its modified values in place.</param>
/// <param name="Modifiers">The gun's modifiers, for the values that depend on the distance.</param>
public sealed record ShotDamage(FirearmDamage Damage, WeaponModifierSum Modifiers)
{
    /// <summary>The share of the damage a player's shield takes on top of it.</summary>
    public double PlayerShieldBonus { get; } = (Modifiers ?? throw new ArgumentNullException(nameof(Modifiers))).Apply(WeaponStat.PlayerArmorDamageBonus, 0);

    /// <summary>The damage of a shot of a gun whose damage depends on its charge, or a beam's on its ramp.</summary>
    /// <param name="charge">The charge or the ramp, 0 to 1.</param>
    /// <returns>This damage times what the firearm's curve gives; this damage for a firearm without a curve.</returns>
    public ShotDamage At(double charge)
    {
        if (Damage.ByCharge.Count == 0 || !double.IsFinite(charge))
        {
            return this;
        }

        double factor = ArcDamageCalculator.Evaluate(Damage.ByCharge, charge, 1);
        return Times(double.IsFinite(factor) ? Math.Max(0, factor) : 0);
    }

    /// <summary>This damage times a factor.</summary>
    /// <param name="factor">The factor.</param>
    /// <returns>The damage.</returns>
    public ShotDamage Times(double factor) => this with { Damage = Damage with { Physical = Damage.Physical * factor } };
}
