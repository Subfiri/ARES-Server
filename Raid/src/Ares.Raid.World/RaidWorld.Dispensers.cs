using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;

namespace Ares.Raid.World;

/// <content>The containers whose contents fall out next to them: the fruit trees.</content>
public sealed partial class RaidWorld
{
    /// <summary>
    /// Drops everything a container (<see cref="LootAcquisitionMethod.Dispenser"/>) holds from its places, spread over them, for anyone to pick up,
    /// and leaves it empty.
    /// </summary>
    /// <param name="container">The container.</param>
    /// <param name="player">User id of the player whose doing it is.</param>
    /// <param name="world">Raid world time.</param>
    internal void Dispense(LootContainer container, long player, double world)
    {
        IReadOnlyList<Vector3D> places = container.Class.DispenserLocations ?? throw new InvalidOperationException($"{container.ClassName} has no places its contents fall from");
        IReadOnlyList<ContainerItem?> items = LootStates.Items(container.Index);
        int next = 0;
        foreach (ContainerItem item in items.OfType<ContainerItem>())
        {
            int piles = Math.Min(item.Amount, places.Count);
            for (int pile = 0; pile < piles; pile++)
            {
                // The first piles take what does not divide evenly. Each pile is an item stack of its own.
                int amount = (item.Amount / piles) + (pile < item.Amount % piles ? 1 : 0);
                ContainerItem part = item with { Id = pile == 0 ? item.Id : Guid.NewGuid(), Amount = amount };
                Pickups.Leave(player, part, container.At(places[next++ % places.Count]), container.Rotation, world);
            }
        }

        LootStates.Store(container.Index, new ContainerItem?[items.Count]);
    }
}
