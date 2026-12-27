using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// Weapon mods a raider fits, exchanges and takes off during a raid. They move like any item, into and out of the mod slots
/// of the guns the player carries, in hand or not; the client offers the slots of the two equipped guns only. A gun in an
/// open world container keeps its mods until it is taken.
/// </summary>
public sealed partial class RaidInventory
{
    // The gun or armor item the player carries whose mod slots a container of the set holds.
    private ContainerItem? ModdedItem(int container) => _handles.Values.SelectMany(handle => Containers[handle].Items)
        .FirstOrDefault(item => item?.ModContainerId == container);

    // Whether the player's items can be moved into and out of a container of the set: not the mod slots of an item in the open
    // world container, nor those no item has any more.
    private bool Accessible(int container) => container == OpenLoot || _handles.ContainsValue(container) || ModdedItem(container) is not null;

    // Whether a mod slot of a carried gun takes an item: each slot is for the mods of one kind.
    private bool TakesMod(ItemContainerSlot slot, ContainerItem item) =>
        Items.WeaponMods.TryGetValue(item.AssetIndex, out WeaponModDefinition? mod)
        && ModdedItem(slot.Parent.Id) is { } gun && Items.Firearms.TryGetValue(gun.AssetIndex, out FirearmDefinition? firearm)
        && slot.Index < firearm.ModSlots.Count && firearm.ModSlots[slot.Index] == mod.ModSlot;

    // Takes the rounds out of a gun's magazine that it no longer holds after a change of its mod slots. Guess: they go where a
    // pickup would, and to the ground without room there, as the rounds of a salvaged gun do.
    private void UnloadExcessRounds(int modContainer)
    {
        if (_handles.ContainsValue(modContainer) || ModdedItem(modContainer) is not { } gun || Firearm(gun) is not { } stats
            || gun.AmmoInClip <= stats.ClipSize || Gun(gun.Id) is not { } position)
        {
            return;
        }

        ItemContainerState[] containers = [.. Containers];
        Replace(containers, position, gun with { AmmoInClip = stats.ClipSize });
        List<ItemContainerState> updated = [.. containers];
        TakeIn(updated, Unloaded(gun, gun.AmmoInClip - stats.ClipSize));
        Containers = updated.AsReadOnly();
    }

    // Rounds taken out of a gun's magazine, as items; none out of one that a single round fills, which cannot be unloaded.
    private List<ContainerItem> Unloaded(ContainerItem gun, int rounds) =>
        rounds > 0 && !FilledByOneRound(gun) && Items.Traits.Of(gun.AssetIndex).Ammunition is { } ammo
            ? New([new ItemAssetAmount(Items.AssetIds[checked((ushort)ammo)], rounds)], 1)
            : [];
}
