namespace Ares.Raid.World.Inventory;

/// <summary>
/// Tracks carried item and attached mod weights, recomputing <see cref="TotalWeight"/> directly from
/// the current item/mod set on every pickup, drop, attach, and detach to guarantee zero floating-point drift.
/// </summary>
public sealed class WeightTracker
{
    private readonly Dictionary<long, ItemEntry> _items = [];

    /// <summary>Exact sum of all carried item base weights and their attached mod weights.</summary>
    public double TotalWeight { get; private set; }

    /// <summary>Number of carried items currently tracked.</summary>
    public int ItemCount => _items.Count;

    /// <summary>Adds or updates a carried item on loot pickup and recalculates total weight immediately.</summary>
    public double Pickup(long itemId, double unitWeight, int quantity = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        double sanitized = ValidateWeight(unitWeight);

        if (_items.TryGetValue(itemId, out ItemEntry? existing))
        {
            existing.BaseWeight = sanitized * quantity;
        }
        else
        {
            _items[itemId] = new ItemEntry(sanitized * quantity);
        }

        return Recalculate();
    }

    /// <summary>Removes a carried item (and any mods attached to it) on drop and recalculates total weight immediately.</summary>
    public double Drop(long itemId)
    {
        _items.Remove(itemId);
        return Recalculate();
    }

    /// <summary>Attaches a mod to a carried item and recalculates total weight immediately.</summary>
    /// <returns>True when the parent item exists and the mod was attached.</returns>
    public bool AttachMod(long parentItemId, long modId, double modWeight)
    {
        double sanitized = ValidateWeight(modWeight);
        if (!_items.TryGetValue(parentItemId, out ItemEntry? item))
        {
            return false;
        }

        item.Mods[modId] = sanitized;
        Recalculate();
        return true;
    }

    /// <summary>Detaches a mod from a carried item and recalculates total weight immediately.</summary>
    /// <returns>True when the mod was attached and removed.</returns>
    public bool DetachMod(long parentItemId, long modId)
    {
        if (!_items.TryGetValue(parentItemId, out ItemEntry? item) || !item.Mods.Remove(modId))
        {
            return false;
        }

        Recalculate();
        return true;
    }

    /// <summary>Computes the authoritative sum of all carried base weights and attached mod weights.</summary>
    public double Recalculate()
    {
        double sum = 0.0;
        foreach (ItemEntry item in _items.Values)
        {
            sum += item.BaseWeight;
            foreach (double modWeight in item.Mods.Values)
            {
                sum += modWeight;
            }
        }

        TotalWeight = sum;
        return sum;
    }

    private static double ValidateWeight(double weight) =>
        double.IsFinite(weight) && weight >= 0.0
            ? weight
            : throw new ArgumentOutOfRangeException(nameof(weight), weight, "Item weight must be finite and non-negative.");

    private sealed class ItemEntry(double baseWeight)
    {
        public double BaseWeight { get; set; } = baseWeight;
        public Dictionary<long, double> Mods { get; } = [];
    }
}
