using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Players;

/// <summary>The zones a shield covers.</summary>
[Flags]
public enum PlayerArmorCoverage : byte
{
    /// <summary>No zone.</summary>
    None = 0,

    /// <summary>The head.</summary>
    Head = 1 << ArmorZone.Head,

    /// <summary>The body.</summary>
    Body = 1 << ArmorZone.Body,

    /// <summary>The legs.</summary>
    Legs = 1 << ArmorZone.Legs,
}

/// <summary>The damage of one damage type in a hit.</summary>
/// <param name="Type">The kind of damage.</param>
/// <param name="Amount">The damage the source deals of it; zero or less deals nothing.</param>
public readonly record struct PlayerDamagePart(ArcDamageType Type, double Amount);

/// <summary>
/// One dose of damage to a player, before the player's shield and resistance. A hit can carry several damage types at once
/// (fire, for example, carries thermal damage and damage that bypasses the shield); the amounts of a type listed twice add up.
/// </summary>
/// <param name="Damage">The damage of each type.</param>
/// <param name="Zone">The zone the hit landed on; null for area damage that names no bone.</param>
/// <param name="BoneMultiplier">The multiplier of the bone (or zone) hit; melee and armor-only damage ignore it.</param>
/// <param name="Falloff">The source's distance falloff multiplier; only blunt and armor-bypass damage fall off.</param>
/// <param name="NoHealthDamageWhileArmored">Whether the weapon deals no health damage to a zone a standing shield covers.</param>
public sealed record PlayerHit(
    IReadOnlyList<PlayerDamagePart> Damage,
    ArmorZone? Zone,
    double BoneMultiplier = 1,
    double Falloff = 1,
    bool NoHealthDamageWhileArmored = false)
{
    /// <summary>A hit of a single damage type.</summary>
    /// <param name="damageType">The kind of damage.</param>
    /// <param name="damage">The damage the source deals; zero or less deals nothing.</param>
    /// <param name="zone">The zone the hit landed on; null for area damage that names no bone.</param>
    /// <param name="boneMultiplier">The multiplier of the bone (or zone) hit.</param>
    /// <param name="falloff">The source's distance falloff multiplier.</param>
    /// <param name="noHealthDamageWhileArmored">Whether the weapon deals no health damage to a zone a standing shield covers.</param>
    public PlayerHit(ArcDamageType damageType, double damage, ArmorZone? zone, double boneMultiplier = 1, double falloff = 1, bool noHealthDamageWhileArmored = false)
        : this([new PlayerDamagePart(damageType, damage)], zone, boneMultiplier, falloff, noHealthDamageWhileArmored)
    {
    }

    /// <summary>Whether <paramref name="other"/> is the same hit: the same damage, in the same order, and the same other values.</summary>
    /// <param name="other">The other hit.</param>
    /// <returns>True when they are equal.</returns>
    public bool Equals(PlayerHit? other) =>
        other is not null && Damage.SequenceEqual(other.Damage) && Zone == other.Zone && BoneMultiplier.Equals(other.BoneMultiplier)
        && Falloff.Equals(other.Falloff) && NoHealthDamageWhileArmored == other.NoHealthDamageWhileArmored;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Damage.Count, Zone, BoneMultiplier, Falloff, NoHealthDamageWhileArmored);
}

/// <summary>A player's equipped shield, as it stands before a hit.</summary>
/// <param name="Health">Its current shield health; at zero it is broken and mitigates nothing.</param>
/// <param name="MaxHealth">Its full shield health, which durability wear is measured against.</param>
/// <param name="MitigationPerPlate">The share of health damage it takes off hits to the zones it covers.</param>
/// <param name="Coverage">The zones it covers.</param>
/// <param name="DurabilityLossFromArmorDamage">Durability it loses when its whole <paramref name="MaxHealth"/> is taken.</param>
public sealed record PlayerShield(
    double Health,
    double MaxHealth,
    double MitigationPerPlate,
    PlayerArmorCoverage Coverage,
    double DurabilityLossFromArmorDamage)
{
    /// <summary>No shield equipped.</summary>
    public static PlayerShield None { get; } = new(0, 0, 0, PlayerArmorCoverage.None, 0);

    /// <summary>The coverage of a shield covering <paramref name="zones"/>.</summary>
    /// <param name="zones">The zones.</param>
    /// <returns>The coverage.</returns>
    public static PlayerArmorCoverage CoverageOf(IEnumerable<ArmorZone> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        return zones.Aggregate(PlayerArmorCoverage.None, (coverage, zone) => coverage | (PlayerArmorCoverage)(1 << (int)zone));
    }

    /// <summary>Whether it covers <paramref name="zone"/>.</summary>
    public bool Covers(ArmorZone zone) => (Coverage & (PlayerArmorCoverage)(1 << (int)zone)) != 0;
}

/// <summary>What one dose of damage did to a player; damage values are the totals over the hit's damage types.</summary>
/// <param name="DamageType">
/// The hit's dominant damage type: the one that took the most health, the first in the order of <see cref="ArcDamageType"/>
/// on a tie, and <see cref="ArcDamageType.Blunt"/> when none took health.
/// </param>
/// <param name="RawDamage">The damage after falloff and the player damage multiplier, before the bone multiplier, shield and resistance.</param>
/// <param name="HealthDamage">The damage to health after the bone multiplier, shield and resistance, before the health floor.</param>
/// <param name="MitigatedByShield">The health damage the shield took off, before resistance.</param>
/// <param name="PreviousHealth">The player's health before the hit.</param>
/// <param name="CurrentHealth">The player's health after the hit.</param>
/// <param name="FloorClamped">Whether the health floor kept health from dropping further (the floor is 0 when damage is lethal).</param>
/// <param name="PreviousShieldHealth">The shield's health before the hit.</param>
/// <param name="CurrentShieldHealth">The shield's health after the hit.</param>
/// <param name="DurabilityLost">The durability the shield lost.</param>
public sealed record PlayerDamageOutcome(
    ArcDamageType DamageType,
    double RawDamage,
    double HealthDamage,
    double MitigatedByShield,
    double PreviousHealth,
    double CurrentHealth,
    bool FloorClamped,
    double PreviousShieldHealth,
    double CurrentShieldHealth,
    double DurabilityLost)
{
    /// <summary>The health the player actually lost.</summary>
    public double HealthDealt => PreviousHealth - CurrentHealth;

    /// <summary>The shield health that was left when the shield's durability ran out: gone with the shield, but no damage.</summary>
    public double ShieldHealthForfeited { get; init; }

    /// <summary>The shield health the hit took.</summary>
    public double ShieldDamage => PreviousShieldHealth - CurrentShieldHealth - ShieldHealthForfeited;

    /// <summary>Whether the hit broke the shield: it had health and has none left.</summary>
    public bool ShieldBroke => PreviousShieldHealth > 0 && CurrentShieldHealth <= 0;

    /// <summary>Whether the hit took the player's last health.</summary>
    public bool ReachedZero => PreviousHealth > 0 && CurrentHealth <= 0;
}
