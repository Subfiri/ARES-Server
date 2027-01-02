using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// Crafting, salvaging and repairing during a raid. Each is one change of the inventory: what it takes is gone in the same
/// step as what it gives arrives, so nothing that ends the raid can come in between. What finds no room is dropped.
/// </summary>
public sealed partial class RaidInventory
{
    /// <summary>
    /// The containers whose items the player's calls reach: equipment, backpack, quick-use slots, auxiliary slots, safe pocket
    /// and an open world container, not those of installed mods.
    /// </summary>
    public IEnumerable<ItemContainerState> Reachable => ((int?[])[Loadout, Backpack, Belt, Auxiliary, SafePouch, OpenLoot]).OfType<int>().Select(container => Containers[container]);

    /// <summary>The item in a slot, as the client names its containers.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The item's inventory identity; null for an empty, hidden or unknown slot.</returns>
    public Guid? ItemIn(ItemContainerSlot slot)
    {
        ItemContainerSlot own = Resolve(slot);
        return Valid(own) && Containers[own.Parent.Id].SearchStatuses?[own.Index] is null or ItemSearchStatus.Shown
            ? Containers[own.Parent.Id].Items[own.Index]?.Id
            : null;
    }

    /// <summary>
    /// The item a client means by a slot: the one that is in it now, if the client was shown that item in that slot. A slot
    /// that got another item since the client last looked, by its own move or by the server's doing, means nothing.
    /// </summary>
    /// <param name="slot">The slot, as the client names its containers.</param>
    /// <param name="shown">The containers the client was shown last.</param>
    /// <returns>The item's inventory identity, or null.</returns>
    public Guid? ItemMeant(ItemContainerSlot slot, IReadOnlyList<ItemContainerState> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return ItemIn(slot) is { } item && shown.FirstOrDefault(state => state.Id == Resolve(slot).Parent.Id) is { } container
            && slot.Index < container.Items.Count && container.Items[slot.Index]?.Id == item ? item : null;
    }

    /// <summary>Pays for a recipe from the carried stacks and takes in what it gives, as a pickup would; what finds no room is dropped.</summary>
    /// <param name="recipe">The recipe.</param>
    /// <returns>False, with nothing changed, when the player carries too little.</returns>
    public bool Craft(FieldRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        List<ItemContainerState> updated = [.. Containers];
        if (!Pay(updated, recipe.Cost))
        {
            return false;
        }

        Finish(updated, New(recipe.Rewards, 1));
        return true;
    }

    /// <summary>
    /// Takes a whole stack apart: the player gets the yield of each of its items, the mods installed in it and the rounds in
    /// its magazine (but not those one round fills, which cannot be unloaded).
    /// </summary>
    /// <param name="id">Inventory identity of the item, in the player's containers or the open world container.</param>
    /// <param name="yields">What one item of an asset id gives, or null when it cannot be salvaged.</param>
    /// <returns>False, with nothing changed, when no such item is there or it cannot be salvaged.</returns>
    public bool Salvage(Guid id, Func<long, IReadOnlyList<ItemAssetAmount>?> yields)
    {
        ArgumentNullException.ThrowIfNull(yields);
        if (IsBuiltIn(id) || Find(id, true) is not { } position || Item(position) is not { Amount: > 0 } item || Items.AssetId(item) is not { } asset
            || yields(asset) is not { } yield)
        {
            return false;
        }

        List<ContainerItem> gained = New(yield, item.Amount);
        gained.AddRange(InstalledMods(item));
        gained.AddRange(Unloaded(item, item.AmmoInClip));

        ItemContainerState[] containers = [.. Containers];
        Replace(containers, position, null);
        containers[position.Container] = ShowingLootSlot(containers[position.Container], position.Slot);
        if (item.ModContainerId is { } mods && mods < containers.Length)
        {
            containers[mods] = containers[mods] with { Items = Array.AsReadOnly(new ContainerItem?[containers[mods].Items.Count]) };
        }

        Finish([.. containers], gained);
        return true;
    }

    /// <summary>
    /// Takes the rounds out of a gun's magazine and gives them to the player as a pickup would; what finds no room is dropped.
    /// </summary>
    /// <param name="id">Inventory identity of the gun, in the player's containers or the open world container.</param>
    /// <returns>False, with nothing changed, when no such gun is there, it is empty or one round fills its magazine.</returns>
    public bool Unload(Guid id)
    {
        if (Find(id, true) is not { } position || Item(position) is not { } gun || Unloaded(gun, gun.AmmoInClip) is not { Count: > 0 } rounds)
        {
            return false;
        }

        ItemContainerState[] containers = [.. Containers];
        Replace(containers, position, gun with { AmmoInClip = 0 });
        Finish([.. containers], rounds);
        return true;
    }

    /// <summary>Pays for the repair of a carried item from the carried stacks and restores its durability, up to its greatest.</summary>
    /// <param name="id">Inventory identity of the item.</param>
    /// <param name="repairs">What repairing an item of an asset id takes and gives, or null when it cannot be repaired.</param>
    /// <returns>The item's durability after it, as a fraction of its greatest; null, with nothing changed, when it cannot be done.</returns>
    public double? Repair(Guid id, Func<long, FieldRepair?> repairs)
    {
        ArgumentNullException.ThrowIfNull(repairs);
        if (Find(id, false) is not { } position || Item(position) is not { Durability: < 1 } item || Items.AssetId(item) is not { } asset
            || repairs(asset) is not { } repair)
        {
            return null;
        }

        List<ItemContainerState> updated = [.. Containers];
        if (!Pay(updated, repair.Cost, id))
        {
            return null;
        }

        ItemContainerState[] containers = [.. updated];
        double durability = Math.Min(1, item.Durability + repair.Durability);
        Replace(containers, position, item with { Durability = durability });
        Commit(containers);
        return durability;
    }

    // Commits a set with new items added to it; what finds no room is dropped.
    private void Finish(List<ItemContainerState> containers, IEnumerable<ContainerItem> gained)
    {
        TakeIn(containers, gained);
        Commit([.. containers]);
    }

    // Adds new items to a set as a pickup would; what finds no room is dropped.
    private void TakeIn(List<ItemContainerState> containers, IEnumerable<ContainerItem> gained)
    {
        foreach (ContainerItem left in gained.Select(item => item with { Amount = Give(containers, item), ModContainerId = null }).Where(item => item.Amount > 0))
        {
            _dropped.Enqueue(left);
        }
    }

    // New items, each amount a number of times over, in stacks no larger than their greatest.
    private List<ContainerItem> New(IReadOnlyList<ItemAssetAmount> amounts, int times)
    {
        List<ContainerItem> made = [];
        foreach (ItemAssetAmount amount in amounts)
        {
            ushort index = checked((ushort)Items.Definitions.UsableIndex(amount.GameAssetId));
            int stack = Math.Max(1, Items.MaxAmount(index));
            for (int left = checked((int)(amount.Amount * times)); left > 0; left -= stack)
            {
                made.Add(new ContainerItem(index, Guid.NewGuid(), Math.Min(stack, left), 1) { Quality = Items.Quality(amount.GameAssetId) });
            }
        }

        return made;
    }

    // Takes a price from the carried stacks of a set (backpack, quick-use, auxiliary, then safe pocket) but never the item being paid
    // for; false when they hold too little, and the set is then not to be used.
    private bool Pay(List<ItemContainerState> containers, IReadOnlyList<ItemAssetAmount> cost, Guid? except = null)
    {
        foreach (ItemAssetAmount price in cost)
        {
            long needed = price.Amount;
            foreach (int handle in (int[])[Backpack, Belt, Auxiliary, SafePouch])
            {
                ContainerItem?[] contents = [.. containers[handle].Items];
                for (int slot = 0; slot < contents.Length && needed > 0; slot++)
                {
                    if (contents[slot] is not { Amount: > 0 } item || item.Id == except || Items.AssetId(item) != price.GameAssetId)
                    {
                        continue;
                    }

                    int taken = (int)Math.Min(needed, item.Amount);
                    contents[slot] = item.Amount == taken ? null : item with { Amount = item.Amount - taken };
                    needed -= taken;
                }

                containers[handle] = containers[handle] with { Items = Array.AsReadOnly(contents) };
            }

            if (needed > 0)
            {
                return false;
            }
        }

        return true;
    }

    // Where an item is in the player's equipment, backpack, quick-use slots, auxiliary slots or safe pocket, or also in the open world container.
    private (int Container, int Slot)? Find(Guid id, bool loot)
    {
        foreach (int? handle in (int?[])[Loadout, Backpack, Belt, Auxiliary, SafePouch, loot ? OpenLoot : null])
        {
            if (handle is not { } container)
            {
                continue;
            }

            IReadOnlyList<ContainerItem?> contents = Containers[container].Items;
            for (int slot = 0; slot < contents.Count; slot++)
            {
                if (contents[slot]?.Id == id)
                {
                    return (container, slot);
                }
            }
        }

        return null;
    }
}
