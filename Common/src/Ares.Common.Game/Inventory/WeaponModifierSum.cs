using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Inventory;

/// <summary>
/// The modifiers of a weapon's quality, upgrades and mods taken together, as the client combines them: of a stat's
/// modifiers the additions add up, what each additive ratio has over 1 adds up, and the other ratios multiply. The stat is
/// then its authored value plus the additions, times both ratios, in single precision like the client's, so that a value
/// both round lands on the same side.
/// </summary>
public sealed class WeaponModifierSum
{
    private readonly Dictionary<WeaponStat, (float Add, float AddMultiply, float Multiply)> _stats = [];

    /// <summary>Combines <paramref name="modifiers"/>, in the order the client applies them: quality, upgrades, mods.</summary>
    /// <param name="modifiers">The modifiers.</param>
    public WeaponModifierSum(IEnumerable<WeaponModifiers> modifiers)
    {
        ArgumentNullException.ThrowIfNull(modifiers);
        foreach (WeaponModifiers source in modifiers)
        {
            if (source is null)
            {
                throw new ArgumentException("Modifier entries must not be null.", nameof(modifiers));
            }

            foreach ((WeaponStat stat, WeaponStatModifier modifier) in source.Stats)
            {
                (float add, float addMultiply, float multiply) = _stats.GetValueOrDefault(stat, (0, 1, 1));
                _stats[stat] = (add + (float)modifier.Add, addMultiply + ((float)modifier.AddMultiply - 1), multiply * (float)modifier.Multiply);
            }

            FiringMode = source.FiringMode ?? FiringMode;
            BlocksSprint = source.BlocksSprint ?? BlocksSprint;
            AiNoise += source.AiNoise;
        }
    }

    /// <summary>How the trigger fires instead of the weapon's own way; the last override counts. Null for none.</summary>
    public FiringMode? FiringMode { get; }

    /// <summary>Whether firing keeps the shooter from sprinting instead of the weapon's own setting; the last override counts. Null for none.</summary>
    public bool? BlocksSprint { get; }

    /// <summary>What a shot is louder for ARCs, in decibels.</summary>
    public double AiNoise { get; }

    /// <summary>A stat's value with its modifiers.</summary>
    /// <param name="stat">The stat.</param>
    /// <param name="authored">Its value without them.</param>
    /// <returns>Its value with them.</returns>
    public double Apply(WeaponStat stat, double authored)
    {
        return _stats.TryGetValue(stat, out (float Add, float AddMultiply, float Multiply) modifier)
            ? ((float)authored + modifier.Add) * modifier.AddMultiply * modifier.Multiply
            : authored;
    }
}
