using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The equipped shield's health, capacity and mitigation, and its wear. A shield's health is its item's
/// <see cref="ContainerItem.ArmorValue"/>, so it keeps it while unequipped, dropped or picked up by another player.
/// </summary>
public sealed partial class RaidInventory
{
    /// <summary>
    /// Available shield health: the equipped shield's health while its durability is positive (full until it is drained),
    /// otherwise 0.
    /// </summary>
    public double ShieldHealth => UsableShield() is { } shield ? ShieldHealthOf(shield.Item, shield.Type) : 0;

    /// <summary>Shield health of the equipped shield when full, while its durability is positive; otherwise 0.</summary>
    public double ShieldMaxHealth => UsableShield()?.Type.MaxArmorHealth ?? 0;

    /// <summary>Fraction of incoming damage the equipped shield absorbs while its durability is positive; otherwise 0.</summary>
    public double ShieldMitigation => UsableShield()?.Type.DamageMitigationPerPlate ?? 0;

    /// <summary>The equipped shield's type while its durability is positive; otherwise null.</summary>
    public ShieldDefinition? ShieldType => UsableShield()?.Type;

    /// <summary>Sets the equipped shield's health, limited to its full health; the shield keeps it while unequipped.</summary>
    /// <param name="health">The new shield health.</param>
    /// <returns>False when no shield with positive durability is equipped.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The health is not a finite number.</exception>
    public bool SetShieldHealth(double health)
    {
        if (!double.IsFinite(health))
        {
            throw new ArgumentOutOfRangeException(nameof(health), health, "The shield health must be a finite number.");
        }

        return UsableShield() is { } shield && ReplaceShield(shield.Item, Math.Clamp(health, 0, shield.Type.MaxArmorHealth), shield.Item.Durability);
    }

    /// <summary>
    /// Wears the equipped shield: lowers its durability (a fraction of its maximum durability) by an amount, down to 0,
    /// where the shield breaks and has no shield health left. The worn shield is what the player carries home.
    /// </summary>
    /// <param name="fraction">Durability lost at the official rate, as a fraction of maximum durability.</param>
    /// <returns>Whether the durability changed: false without an equipped shield with positive durability, or for no wear.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative or not a finite number.</exception>
    public bool WearShield(double fraction)
    {
        double lost = DurabilityLost(fraction);
        return lost > 0 && Shield is { Durability: > 0 } shield && ReplaceShield(shield, shield.ArmorValue, Math.Max(0, shield.Durability - lost));
    }

    // Shield health of a shield item: its own value, else full.
    private static double ShieldHealthOf(ContainerItem item, ShieldDefinition type) => item.ArmorValue ?? type.MaxArmorHealth;

    // Every change of the equipped shield item's shield health and durability. A durability change is part of the item
    // state the pawn blackboard carries, so it counts as an inventory change; shield health alone is not.
    private bool ReplaceShield(ContainerItem shield, double? armorValue, double durability)
    {
        if (armorValue.Equals(shield.ArmorValue) && durability.Equals(shield.Durability))
        {
            return true;
        }

        ItemContainerState[] updated = [.. Containers];
        ContainerItem?[] loadout = [.. updated[Loadout].Items];
        loadout[InventoryBlackboard.ArmorSlot] = shield with { ArmorValue = armorValue, Durability = durability };
        updated[Loadout] = updated[Loadout] with { Items = Array.AsReadOnly(loadout) };
        Containers = Array.AsReadOnly(updated);
        if (durability.Equals(shield.Durability))
        {
            return true;
        }

        Version++;
        Blackboard = EncodeContainers(Version);
        return true;
    }

    // The equipped shield and its type while its durability is positive.
    private (ContainerItem Item, ShieldDefinition Type)? UsableShield() =>
        Shield is { Durability: > 0 } shield && Items.Shields.TryGetValue(shield.AssetIndex, out ShieldDefinition? type) ? (shield, type) : null;
}
