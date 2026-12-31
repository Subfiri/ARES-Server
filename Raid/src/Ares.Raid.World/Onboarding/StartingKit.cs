using System.Collections.Immutable;
using Ares.Raid.World.Inventory;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Onboarding;

/// <summary>What a new player has with them in their first raid, which they start with nothing of their own.</summary>
internal static class StartingKit
{
    /// <summary>Gives a raider the items as if they picked them up, so each goes where the client would put it.</summary>
    /// <param name="inventory">The raider's inventory.</param>
    /// <param name="items">The items, in the order they are given.</param>
    /// <param name="definitions">The game's items.</param>
    /// <exception cref="WorldPreparationException">An item is not one of the game's, or does not fit.</exception>
    public static void Give(RaidInventory inventory, ImmutableArray<StartingItem> items, IEnumerable<ItemDefinition> definitions)
    {
        Dictionary<string, ItemDefinition> byAsset = definitions.ToDictionary(item => item.DataAsset, StringComparer.Ordinal);
        foreach (StartingItem item in items)
        {
            if (!byAsset.TryGetValue(item.DataAsset, out ItemDefinition? definition))
            {
                throw new WorldPreparationException($"The onboarding raid starts with {item.DataAsset}, which is no item");
            }

            for (int left = item.Amount; left > 0; left -= definition.MaxStack)
            {
                ContainerItem stack = new(checked((ushort)definition.UsableIndex), Guid.NewGuid(), Math.Min(left, definition.MaxStack), item.Durability) { Quality = item.Quality };
                if (inventory.PickUp(stack) != stack.Amount)
                {
                    throw new WorldPreparationException($"There is no room for {definition.TechnicalName} at the start of the onboarding raid");
                }
            }
        }
    }
}
