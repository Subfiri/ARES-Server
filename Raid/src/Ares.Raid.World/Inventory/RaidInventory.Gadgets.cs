using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

public sealed partial class RaidInventory
{
    /// <summary>
    /// Wears an item in the quick-use belt: lowers its durability (a fraction of its maximum durability) by an amount,
    /// down to 0. Mirrors <see cref="WearShield"/>.
    /// </summary>
    /// <param name="item">Inventory identity of the belt item.</param>
    /// <param name="fraction">Durability lost, as a fraction of maximum durability.</param>
    /// <returns>Whether the durability changed: false when absent, already at 0, or for no wear.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative or not a finite number.</exception>
    public bool WearBeltItem(Guid item, double fraction)
    {
        if (!double.IsFinite(fraction) || fraction < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fraction), fraction, "The wear must be a finite, non-negative number.");
        }

        if (fraction == 0)
        {
            return false;
        }

        ItemContainerState[] updated = [.. Containers];
        ContainerItem?[] belt = [.. updated[Belt].Items];
        for (int slot = 0; slot < belt.Length; slot++)
        {
            if (belt[slot] is not { } carried || carried.Id != item)
            {
                continue;
            }

            if (carried.Durability <= 0)
            {
                return false;
            }

            double next = Math.Max(0, carried.Durability - fraction);
            if (next.Equals(carried.Durability))
            {
                return false;
            }

            belt[slot] = carried with { Durability = next };
            updated[Belt] = updated[Belt] with { Items = Array.AsReadOnly(belt) };
            Containers = Array.AsReadOnly(updated);
            Version++;
            Blackboard = EncodeContainers(Version);
            return true;
        }

        return false;
    }
}
