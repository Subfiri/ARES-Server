using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>Items an interaction asks the player to carry, such as the key of a locked door, and items a use consumes.</summary>
public sealed partial class RaidInventory
{
    /// <summary>How many items of <paramref name="assetIndexes"/> the carried containers hold, counting stack amounts.</summary>
    /// <param name="assetIndexes">Asset indexes of the items.</param>
    /// <returns>The amount carried.</returns>
    public int Carrying(IReadOnlySet<ushort> assetIndexes)
    {
        ArgumentNullException.ThrowIfNull(assetIndexes);
        return Carried.SelectMany(container => container.Items).OfType<ContainerItem>().Where(item => assetIndexes.Contains(item.AssetIndex)).Sum(item => item.Amount);
    }

    /// <summary>How many of an item the carried containers hold, counting stack amounts.</summary>
    /// <param name="assetId">Asset id of the item.</param>
    /// <returns>The amount carried.</returns>
    public int Carrying(long assetId) => Carried.Sum(container => Holding(container, assetId));

    /// <summary>How many of an item are in the Safe Pocket, counting stack amounts.</summary>
    /// <param name="assetId">Asset id of the item.</param>
    /// <returns>The amount.</returns>
    public int InSafePouch(long assetId) => Holding(Containers[SafePouch], assetId);

    private int Holding(ItemContainerState container, long assetId) =>
        container.Items.OfType<ContainerItem>().Where(item => Items.AssetId(item) == assetId).Sum(item => item.Amount);

    /// <summary>Takes <paramref name="amount"/> items of <paramref name="assetIndexes"/> from the carried containers, first slots first.</summary>
    /// <param name="assetIndexes">Asset indexes of the items.</param>
    /// <param name="amount">How many to take.</param>
    /// <returns>Whether they were taken; nothing changes when the carried containers hold fewer.</returns>
    public bool Take(IReadOnlySet<ushort> assetIndexes, int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        if (Carrying(assetIndexes) < amount)
        {
            return false;
        }

        ItemContainerState[] updated = [.. Containers];
        int needed = amount;
        for (int container = 0; container < updated.Length && needed > 0; container++)
        {
            if (updated[container].Id == OpenLoot)
            {
                continue;
            }

            ContainerItem?[] contents = [.. updated[container].Items];
            for (int slot = 0; slot < contents.Length && needed > 0; slot++)
            {
                if (contents[slot] is not { } item || !assetIndexes.Contains(item.AssetIndex))
                {
                    continue;
                }

                int taken = Math.Min(needed, item.Amount);
                contents[slot] = item.Amount == taken ? null : item with { Amount = item.Amount - taken };
                needed -= taken;
            }

            updated[container] = updated[container] with { Items = Array.AsReadOnly(contents) };
        }

        Containers = Array.AsReadOnly(updated);
        Version++;
        Blackboard = EncodeContainers(Version);
        return true;
    }

    /// <summary>
    /// Takes <paramref name="amount"/> from the stack of one carried item; a stack that runs out leaves its slot empty.
    /// </summary>
    /// <param name="item">Inventory identity of the item.</param>
    /// <param name="amount">How many to take.</param>
    /// <returns>Whether they were taken; nothing changes when no carried container holds the item or its stack is smaller.</returns>
    public bool TakeFrom(Guid item, int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        ItemContainerState[] updated = [.. Containers];
        for (int container = 0; container < updated.Length; container++)
        {
            if (updated[container].Id == OpenLoot)
            {
                continue;
            }

            ContainerItem?[] contents = [.. updated[container].Items];
            int slot = Array.FindIndex(contents, entry => entry?.Id == item);
            if (slot < 0)
            {
                continue;
            }

            if (contents[slot] is not { } stack || stack.Amount < amount)
            {
                return false;
            }

            contents[slot] = stack.Amount == amount ? null : stack with { Amount = stack.Amount - amount };
            updated[container] = updated[container] with { Items = Array.AsReadOnly(contents) };
            Containers = Array.AsReadOnly(updated);
            Version++;
            Blackboard = EncodeContainers(Version);
            if (Items.Carried.GetValueOrDefault(stack.AssetIndex) is { Category: ItemCategory.Consumable } consumable)
            {
                Consumed?.Invoke(consumable);
            }

            return true;
        }

        return false;
    }

    /// <summary>Called when a use took a consumable (<see cref="ItemCategory.Consumable"/>); what players throw or put down is none.</summary>
    internal Action<ItemDefinition>? Consumed { get; set; }
}
