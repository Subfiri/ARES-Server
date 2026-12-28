using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// Where an item goes that a player picks up or makes. The client counts every one of these places as room and lets a
/// pickup fly to the character as soon as it fits, so a place the raid leaves out shows as an item that comes back.
/// </summary>
public sealed partial class RaidInventory
{
    /// <summary>
    /// Adds an item picked up from the world: tops up carried stacks of the same item, then uses the first empty slot that
    /// takes it. Guns and shields go into the loadout, quick-use items and ammunition into the quick-use slots, everything
    /// else into the backpack, as long as there is room.
    /// </summary>
    /// <param name="item">The picked-up item.</param>
    /// <returns>The amount taken; less than the item's amount when the rest did not fit and stays in the world.</returns>
    public int PickUp(ContainerItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Amount <= 0)
        {
            return 0;
        }

        List<ItemContainerState> updated = [.. Containers];
        int taken = item.Amount - Give(updated, item);
        if (taken <= 0)
        {
            return taken;
        }

        Commit([.. updated]);
        Taken?.Invoke(item, taken);
        return taken;
    }

    // Puts an item into the carried containers of a set as a pickup does: onto carried stacks of the same item, then into
    // the first empty slot that takes it. Returns the amount that did not fit.
    private int Give(List<ItemContainerState> containers, ContainerItem item)
    {
        // The item can be of a type this inventory never held (loose loot, another player's drop, a crafted item), and so can its mods.
        foreach (ContainerItem held in (item.Mods ?? []).OfType<ContainerItem>().Prepend(item))
        {
            _unitWeights.TryAdd(held.AssetIndex, Items.UnitWeights.GetValueOrDefault(held.AssetIndex));
        }

        int remaining = FillStacks(containers, item);
        if (remaining == 0 || EmptySlot(containers, item) is not { } empty)
        {
            return remaining;
        }

        List<int> free = FreeModContainers(containers);
        List<ItemContainerState> withMods = [.. containers];
        ContainerItem placed = WithModContainer(item with { Amount = remaining }, withMods, [.. free]);
        if (OpenLoot is null && !ItemContainerState.Fit(withMods))
        {
            // The empty mod containers, such as those of dropped weapons, make room.
            int inUse = CountInUse(containers, free);
            withMods = [.. containers.Take(inUse)];
            placed = WithModContainer(item with { Amount = remaining }, withMods, [.. free.Where(id => id < inUse)], crowded: true);
        }

        // A new mod container cannot follow an open world container, which must stay last.
        if ((OpenLoot is not null && withMods.Count != containers.Count) || !ItemContainerState.Fit(withMods))
        {
            return remaining;
        }

        // The mod container may be a new one or a free one that now holds the item's mods.
        containers.Clear();
        containers.AddRange(withMods);
        ContainerItem?[] contents = [.. containers[empty.Parent.Id].Items];
        contents[empty.Index] = placed;
        containers[empty.Parent.Id] = containers[empty.Parent.Id] with { Items = Array.AsReadOnly(contents) };
        return 0;
    }

    // Tops up the carried stacks of an item; returns the amount left. The client fills stacks in this order.
    private int FillStacks(List<ItemContainerState> containers, ContainerItem item)
    {
        int remaining = item.Amount;
        int maximum = Items.MaxAmount(item.AssetIndex);
        foreach (int handle in (int[])[Auxiliary, Belt, SafePouch, Backpack])
        {
            ContainerItem?[] contents = [.. containers[handle].Items];
            bool changed = false;
            for (int slot = 0; slot < contents.Length && remaining > 0; slot++)
            {
                if (contents[slot] is not { } stack || stack.AssetIndex != item.AssetIndex || stack.Amount >= maximum)
                {
                    continue;
                }

                int added = Math.Min(remaining, maximum - stack.Amount);
                contents[slot] = stack with { Amount = stack.Amount + added };
                remaining -= added;
                changed = true;
            }

            if (changed)
            {
                containers[handle] = containers[handle] with { Items = Array.AsReadOnly(contents) };
            }
        }

        return remaining;
    }

    // The first empty carried slot that takes an item, if any. Only guns and shields find one in the loadout.
    private ItemContainerSlot? EmptySlot(List<ItemContainerState> containers, ContainerItem item)
    {
        int[] order = Items.QuickSlotItems.Contains(item.AssetIndex)
            ? [Loadout, Auxiliary, Belt, Backpack, SafePouch]
            : [Loadout, Backpack, SafePouch, Belt, Auxiliary];
        foreach (int handle in order)
        {
            for (int index = 0; index < containers[handle].Items.Count; index++)
            {
                ItemContainerSlot slot = new(new ItemContainerHandle(handle, 0), (ushort)index);
                if (containers[handle].Items[index] is null && Allows(slot, item))
                {
                    return slot;
                }
            }
        }

        return null;
    }
}
