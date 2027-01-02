using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>What the ambush of a new player's first raid takes.</summary>
public sealed partial class RaidInventory
{
    // The slots of the equipped items that are emptied: the two weapons and the shield. The melee weapon stays.
    private const int RobbedLoadoutSlots = 3;

    /// <summary>
    /// Takes the weapons, the shield and everything in the backpack, the quick-use and the auxiliary slots, with the mods in it.
    /// The Safe Pocket and the augment with the items built into it stay.
    /// </summary>
    public void Rob()
    {
        ItemContainerState[] updated = [.. Containers];
        Empty(Loadout, RobbedLoadoutSlots);
        Empty(Backpack, int.MaxValue);
        Empty(Belt, int.MaxValue);
        Empty(Auxiliary, int.MaxValue);
        Containers = Array.AsReadOnly(updated);
        Version++;
        Blackboard = EncodeContainers(Version);
        return;

        // Empties the first slots of a container, and the mod containers of what was in them.
        void Empty(int container, int slots)
        {
            ContainerItem?[] contents = [.. updated[container].Items];
            for (int slot = 0; slot < Math.Min(slots, contents.Length); slot++)
            {
                if (contents[slot]?.ModContainerId is { } mods && mods < updated.Length && mods != OpenLoot)
                {
                    Empty(mods, int.MaxValue);
                }

                contents[slot] = contents[slot] is { } item && IsBuiltIn(item.Id) ? item : null;
            }

            updated[container] = updated[container] with { Items = Array.AsReadOnly(contents) };
        }
    }
}
