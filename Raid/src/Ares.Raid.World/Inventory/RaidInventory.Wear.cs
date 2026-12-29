using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>How fast gear wears in this raid, and the wear of carried items other than the equipped shield and the weapons.</summary>
public sealed partial class RaidInventory
{
    private readonly double _wearRate;

    /// <summary>
    /// Wears a carried item: lowers its durability (a fraction of its maximum durability) by an amount, down to 0. The worn
    /// item is what the player carries home.
    /// </summary>
    /// <param name="item">Inventory identity of the item.</param>
    /// <param name="fraction">Durability lost at the official rate, as a fraction of maximum durability.</param>
    /// <returns>Whether the durability changed: false for no wear, or when no carried container holds the item or it is worn out.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative or not a finite number.</exception>
    public bool WearCarriedItem(Guid item, double fraction)
    {
        double lost = DurabilityLost(fraction);
        if (lost == 0)
        {
            return false;
        }

        ItemContainerState[] updated = [.. Containers];
        for (int container = 0; container < updated.Length; container++)
        {
            int slot = updated[container].Id == OpenLoot ? -1 : updated[container].Items.ToList().FindIndex(entry => entry?.Id == item);
            if (slot < 0 || updated[container].Items[slot] is not { Durability: > 0 } worn)
            {
                continue;
            }

            ContainerItem?[] contents = [.. updated[container].Items];
            contents[slot] = worn with { Durability = Math.Max(0, worn.Durability - lost) };
            updated[container] = updated[container] with { Items = Array.AsReadOnly(contents) };
            Containers = Array.AsReadOnly(updated);
            Version++;
            Blackboard = EncodeContainers(Version);
            return true;
        }

        return false;
    }

    /// <summary>The durability anything that wears gear takes from it in this raid. Every loss of durability goes through here.</summary>
    /// <param name="fraction">Durability lost at the official rate, as a fraction of maximum durability.</param>
    /// <returns>The durability lost.</returns>
    internal double DurabilityLost(double fraction) => double.IsFinite(fraction) && fraction >= 0
        ? fraction * _wearRate
        : throw new ArgumentOutOfRangeException(nameof(fraction), fraction, "The wear must be a finite, non-negative number.");
}
