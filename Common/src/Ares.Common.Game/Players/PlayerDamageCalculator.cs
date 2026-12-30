using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Players;

/// <summary>
/// Works out what damage does to a player and their shield, as the game's damage execution and health component do,
/// without keeping any state: callers pass the current health and shield and apply the outcome.
/// <para>
/// Each damage type of the hit counts on its own and the results add up. Its raw damage is its amount times the source's
/// falloff (blunt and armor-bypass damage only) and the player damage multiplier. Health takes the raw damage times the
/// bone multiplier (not for melee), times the shield's mitigation, times one minus the player's resistance to the type. A
/// standing shield mitigates a hit on a zone it covers by its mitigation per plate (leaving at least
/// <see cref="MinMitigationFraction"/>); area damage that names no bone is mitigated by the covered zones' share of the
/// body. Armor-bypass damage meets neither shield nor resistance and takes no shield health; armor-only damage takes only
/// shield health. The mitigation is decided once per hit.
/// </para>
/// <para>
/// A hit on a zone the shield covers, or area damage, takes the raw damage of its other types from the shield, at most
/// what it has, and the shield loses durability in proportion to its full health. Its mitigation is decided before it
/// takes damage, so a hit that breaks it is still mitigated in full.
/// </para>
/// </summary>
public static class PlayerDamageCalculator
{
    /// <summary>The smallest share of health damage a shield lets through.</summary>
    public const double MinMitigationFraction = 0.05;

    /// <summary>The head's share of the body when area damage meets a shield.</summary>
    public const double HeadAreaShare = 4.0 / 23;

    /// <summary>The body's share of the body when area damage meets a shield.</summary>
    public const double BodyAreaShare = 10.0 / 23;

    /// <summary>The legs' share of the body when area damage meets a shield.</summary>
    public const double LegsAreaShare = 9.0 / 23;

    /// <summary>What <paramref name="hit"/> does to a player with <paramref name="health"/> and <paramref name="shield"/>.</summary>
    /// <param name="rules">The player damage rules: the player damage multiplier and the health floor.</param>
    /// <param name="hit">The damage.</param>
    /// <param name="shield">The player's shield; <see cref="PlayerShield.None"/> without one.</param>
    /// <param name="health">The player's current health.</param>
    /// <param name="resistances">The player's resistance to each damage type (a value above 1 counts as 1); none by default.</param>
    /// <returns>The outcome; health and shield stay as they are when the hit deals no damage.</returns>
    public static PlayerDamageOutcome Damage(PlayerDamageRules rules, PlayerHit hit, PlayerShield shield, double health,
        IReadOnlyDictionary<ArcDamageType, double>? resistances = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(hit);
        ArgumentNullException.ThrowIfNull(shield);
        double mitigation = Mitigation(hit, shield);
        (double raw, double healthDamage, double mitigated, double shieldDamage) = (0, 0, 0, 0);
        ArcDamageType dominant = ArcDamageType.Blunt;
        double highest = 0;
        foreach (IGrouping<ArcDamageType, PlayerDamagePart> part in hit.Damage.GroupBy(part => part.Type).OrderBy(group => group.Key))
        {
            ArcDamageType type = part.Key;
            double falloff = type is ArcDamageType.Blunt or ArcDamageType.ArmorBypass ? hit.Falloff : 1;
            double typeRaw = part.Sum(entry => entry.Amount) * falloff * rules.DamageMultiplier;
            if (!(typeRaw > 0) || !double.IsFinite(typeRaw))
            {
                continue;
            }

            double bone = type == ArcDamageType.Melee ? 1 : hit.BoneMultiplier;
            double boned = Math.Max(0, typeRaw * bone);
            if (!double.IsFinite(boned))
            {
                continue;
            }

            double rawResistance = resistances?.GetValueOrDefault(type) ?? 0;
            double resistance = double.IsFinite(rawResistance) ? Math.Min(1, rawResistance) : 0;
            (double taken, double typeMitigated, double typeShield) = type switch
            {
                ArcDamageType.ArmorBypass => (boned, 0, 0),
                ArcDamageType.ArmorOnly => (0, 0, typeRaw),
                _ => (boned * mitigation * (1 - resistance), (1 - mitigation) * boned, typeRaw),
            };
            raw += typeRaw;
            healthDamage += taken;
            mitigated += typeMitigated;
            shieldDamage += typeShield;
            if (highest < taken)
            {
                (dominant, highest) = (type, taken);
            }
        }

        if (!(raw > 0))
        {
            return new PlayerDamageOutcome(dominant, 0, 0, 0, health, health, false, shield.Health, shield.Health, 0);
        }

        double floor = Math.Min(health, rules.EffectiveHealthFloor);
        double unclamped = health - healthDamage;
        double currentHealth = Math.Max(unclamped, floor);
        bool wearsShield = hit.Zone is not { } zone || shield.Covers(zone);
        double shieldTaken = wearsShield && shield.Health > 0 ? Math.Min(shieldDamage, shield.Health) : 0;
        double durability = shieldTaken > 0 && shield.MaxHealth > 0 ? shield.DurabilityLossFromArmorDamage * shieldTaken / shield.MaxHealth : 0;
        return new PlayerDamageOutcome(dominant, raw, healthDamage, mitigated, health, currentHealth, unclamped < floor, shield.Health, shield.Health - shieldTaken,
            durability);
    }

    /// <summary>
    /// The share of health damage the shield lets through: on a covered zone of a standing shield, one minus its
    /// mitigation per plate (at least <see cref="MinMitigationFraction"/>, nothing for a weapon that deals no health
    /// damage while armored); for area damage the mitigation per plate is scaled by the covered zones' share of the body.
    /// </summary>
    public static double Mitigation(PlayerHit hit, PlayerShield shield)
    {
        ArgumentNullException.ThrowIfNull(hit);
        ArgumentNullException.ThrowIfNull(shield);
        if (hit.Zone is { } zone)
        {
            if (!shield.Covers(zone) || !(shield.Health > 0))
            {
                return 1;
            }

            return hit.NoHealthDamageWhileArmored ? 0 : Math.Clamp(1 - shield.MitigationPerPlate, MinMitigationFraction, 1);
        }

        double share = Math.Clamp(Share(shield, ArmorZone.Head, HeadAreaShare) + Share(shield, ArmorZone.Body, BodyAreaShare)
            + Share(shield, ArmorZone.Legs, LegsAreaShare), 0, 1);
        if (!(shield.Health > 0))
        {
            return 1;
        }

        return hit.NoHealthDamageWhileArmored && share > 0 ? 0 : Math.Clamp(1 - (shield.MitigationPerPlate * share), MinMitigationFraction, 1);
    }

    private static double Share(PlayerShield shield, ArmorZone zone, double share) => shield.Covers(zone) ? share : 0;
}
