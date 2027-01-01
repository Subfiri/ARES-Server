using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>Items an interaction asks the player to carry, such as the key of a locked door, and items a use consumes.</summary>
public sealed partial class RaidInventory
{
    /// <summary>Whether a stack of 0 may be at hand, which <see cref="DropEmptyStacks"/> then looks for.</summary>
    public bool HasEmptyStacks { get; private set; }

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
    /// <param name="keepsEmpty">
    /// Whether a stack that runs out stays in its slot instead, with an amount of 0, until <see cref="DropEmptyStacks"/>: for an item
    /// with a remote, unless the raider has another stack of it at hand.
    /// </param>
    /// <returns>Whether they were taken; nothing changes when no carried container holds the item or its stack is smaller.</returns>
    public bool TakeFrom(Guid item, int amount, bool keepsEmpty = false)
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

            bool empty = stack.Amount == amount;
            bool stays = empty && keepsEmpty && AtHand(stack.AssetIndex).All(other => other.Id == item);
            HasEmptyStacks |= stays;
            contents[slot] = empty && !stays ? null : stack with { Amount = stack.Amount - amount };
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

    /// <summary>Takes the empty stacks away that <see cref="TakeFrom"/> kept and nobody needs any more.</summary>
    /// <param name="needed">Whether the empty stack of an item has to stay, by its index in the catalogue.</param>
    public void DropEmptyStacks(Func<ushort, bool> needed)
    {
        ArgumentNullException.ThrowIfNull(needed);
        HasEmptyStacks = false;
        ItemContainerState[] updated = [.. Containers];
        bool dropped = false;
        foreach (int container in (int[])[Belt, Auxiliary])
        {
            ContainerItem?[] contents = [.. updated[container].Items];
            for (int slot = 0; slot < contents.Length; slot++)
            {
                if (contents[slot] is not { Amount: 0 } empty)
                {
                    continue;
                }

                if (AtHand(empty.AssetIndex).Count() == 1 && needed(empty.AssetIndex))
                {
                    HasEmptyStacks = true;
                    continue;
                }

                contents[slot] = null;
                dropped = true;
            }

            updated[container] = updated[container] with { Items = Array.AsReadOnly(contents) };
        }

        if (!dropped)
        {
            return;
        }

        Containers = Array.AsReadOnly(updated);
        Version++;
        Blackboard = EncodeContainers(Version);
    }

    // The stacks of an item that can be drawn.
    private IEnumerable<ContainerItem> AtHand(ushort asset) =>
        Containers[Belt].Items.Concat(Containers[Auxiliary].Items).OfType<ContainerItem>().Where(item => item.AssetIndex == asset);

    /// <summary>Called when a use took a consumable (<see cref="ItemCategory.Consumable"/>); what players throw or put down is none.</summary>
    internal Action<ItemDefinition>? Consumed { get; set; }
}
