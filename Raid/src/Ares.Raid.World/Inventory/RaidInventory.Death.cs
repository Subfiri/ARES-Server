using Ares.Common.GameData;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>What a dying raider leaves on their body.</summary>
public sealed partial class RaidInventory
{
    /// <summary>
    /// The items a dying raider's body holds, in the order the raider carried them (equipped items, backpack, quick-use,
    /// auxiliary, then the Safe Pocket unless it goes home), each weapon keeping its installed mods in its mod slots, and the
    /// equipped augment last: the augment breaks as its owner dies. Items destroyed with their owner are left out; a broken
    /// item (durability 0 or less, the augment included) becomes what the first matching broken item transform makes of it,
    /// any other item what the first matching direct transform makes of it. Items in an open world container belong to that
    /// container. The live inventory does not change.
    /// </summary>
    /// <param name="death">The character class's death rules.</param>
    /// <param name="catalog">The game's items.</param>
    /// <param name="keepSafePocket">Whether the Safe Pocket items go home with the player rather than onto the body.</param>
    /// <returns>The body's items.</returns>
    public IReadOnlyList<ContainerItem> DeathDrops(PlayerDownedDefinition death, ItemCatalog catalog, bool keepSafePocket)
    {
        ArgumentNullException.ThrowIfNull(death);
        ArgumentNullException.ThrowIfNull(catalog);
        List<ContainerItem> dropped = [];
        int[] containers = keepSafePocket ? [Loadout, Backpack, Belt, Auxiliary] : [Loadout, Backpack, Belt, Auxiliary, SafePouch];
        foreach (int container in containers)
        {
            foreach (ContainerItem item in Containers[container].Items.OfType<ContainerItem>())
            {
                dropped.Add(WithDeathMods(item));
            }
        }

        if (_augment is not null)
        {
            dropped.Add(_augment with { Durability = 0 });
        }

        return [.. dropped.SelectMany(item => DeathTransform(item, death, catalog))];

        // An item with its installed mods kept in its mod slots (and theirs), rather than flattened as separate items.
        ContainerItem WithDeathMods(ContainerItem item)
        {
            if (item.ModContainerId is not { } mods || mods >= Containers.Count || mods == OpenLoot)
            {
                return item with { ModContainerId = null };
            }

            IReadOnlyList<ContainerItem?> slots = Containers[mods].Items;
            if (slots.All(mod => mod is null))
            {
                return item with { ModContainerId = null, Mods = null };
            }

            ContainerItem?[] attached = [.. slots.Select(mod => mod is null ? null : WithDeathMods(mod))];
            return item with { ModContainerId = null, Mods = Array.AsReadOnly(attached) };
        }
    }

    /// <summary>
    /// What one of a dying raider's items becomes: nothing when it is destroyed with its owner; for a broken item
    /// (durability 0 or less), the first broken item transform whose item type tags it has; else the first such direct
    /// transform; else the item itself. A transform gives its output item, the item's amount times the output amount, in
    /// stacks of at most the output item's largest stack.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="death">The character class's death rules.</param>
    /// <param name="catalog">The game's items.</param>
    /// <returns>What lies on the body in its place.</returns>
    public static IReadOnlyList<ContainerItem> DeathTransform(ContainerItem item, PlayerDownedDefinition death, ItemCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(death);
        ArgumentNullException.ThrowIfNull(catalog);
        if (item.AssetIndex >= catalog.All.Length)
        {
            return [item];
        }

        ItemDefinition definition = catalog.All[item.AssetIndex];
        if (death.ItemsDestroyedWithOwner.Contains(definition.TechnicalName, StringComparer.Ordinal))
        {
            return [];
        }

        IEnumerable<ItemTransform> transforms = item.Durability <= 0 ? death.DeathBrokenItemTransforms : [];
        if (transforms.Concat(death.DeathDirectItemTransforms).FirstOrDefault(transform => transform.TargetItemTags.Any(definition.ItemTypeTags.Contains)) is not { } match
            || !catalog.ByTechnicalName.TryGetValue(match.OutputItem, out ItemDefinition? output))
        {
            return [item];
        }

        int amount = checked(item.Amount * match.OutputAmount);
        int stack = Math.Max(1, output.MaxStack);
        List<ContainerItem> made = [];
        for (int left = amount; left > 0; left -= stack)
        {
            made.Add(new ContainerItem(checked((ushort)output.UsableIndex), Guid.NewGuid(), Math.Min(stack, left), NewItemMaxDurability));
        }

        return made;
    }
}
