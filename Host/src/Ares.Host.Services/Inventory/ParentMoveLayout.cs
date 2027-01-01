using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Places a batch's parent moves on the inventory its quantity operations left. Every moving item is lifted out
/// first, so swaps and capacity reductions are checked against the final layout rather than an intermediate one.
/// </summary>
internal static class ParentMoveLayout
{
    /// <summary>
    /// Moves each item named by <paramref name="parentMoves"/> to its first requested parent, skipping items the batch
    /// consumed; the last move of an item wins. An installed weapon mod moves out of its weapon, and a move to a weapon's mod
    /// slot installs the mod there. <paramref name="augmentSlotId"/> is the augment slot's structural id, whose
    /// augment decides the carried containers the other moves see. Items whose position changes are stamped with
    /// <paramref name="etag"/> and <paramref name="updatedAt"/>, and <paramref name="moved"/> says whether any did. Returns
    /// null when a move names an item the player does not own, leaves a split stack unplaced, or targets a slot that is
    /// occupied, full, inactive or does not accept the item; throws <see cref="InvalidDataException"/> for an unknown
    /// destination.
    /// </summary>
    internal static PlayerInventory? Apply(InventoryCatalog catalog, long userId, AppliedOperations applied, IEnumerable<SetItemParents> parentMoves, string augmentSlotId,
        string etag, long updatedAt, out bool moved)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(applied);
        ArgumentNullException.ThrowIfNull(parentMoves);
        ArgumentException.ThrowIfNullOrWhiteSpace(augmentSlotId);
        moved = false;
        PlayerInventory candidate = applied.Inventory;
        // The owned items and the mods installed in them; a mod names its weapon, whose area is the mod's.
        Dictionary<string, (InventoryArea Area, OwnedItem Item, string? Weapon)> owned = new(StringComparer.Ordinal);
        foreach (InventoryArea area in Enum.GetValues<InventoryArea>())
        {
            foreach (OwnedItem item in InventoryAreas.Items(candidate, area))
            {
                owned.Add(item.InstanceId, (area, item, null));
                foreach (OwnedItem mod in item.Mods ?? [])
                {
                    owned.Add(mod.InstanceId, (area, mod, item.InstanceId));
                }
            }
        }

        Dictionary<string, SetItemParents> moves = new(StringComparer.Ordinal);
        foreach (SetItemParents operation in parentMoves.Where(operation => !applied.Consumed.Contains(operation.ItemInstanceId)))
        {
            if (!owned.ContainsKey(operation.ItemInstanceId))
            {
                return null;
            }

            moves[operation.ItemInstanceId] = operation;
        }

        if (!applied.Created.All(moves.ContainsKey))
        {
            return null;
        }

        // Lift every moving item out of its area, and every moving mod out of its weapon.
        candidate = Enum.GetValues<InventoryArea>().Aggregate(candidate, (state, area) => InventoryAreas.WithItems(state, area,
            [.. InventoryAreas.Items(state, area).Where(item => !moves.ContainsKey(item.InstanceId)).Select(WithoutMovingMods)]));

        OwnedItem? finalAugment = candidate.Loadout.Augment;
        foreach (SetItemParents move in moves.Values.Where(move => move.ParentInstanceIds[0] == augmentSlotId))
        {
            if (finalAugment is not null)
            {
                return null;
            }

            finalAugment = owned[move.ItemInstanceId].Item with { Slot = null };
        }

        // Mods are installed last: their weapon may itself be moving, and has mod slots again once it is placed.
        InventoryProjection projection = InventoryProjection.ForOperations(catalog, userId, candidate with { Loadout = candidate.Loadout with { Augment = finalAugment } });
        List<SetItemParents> installs = [];
        // A stash with more items than slots takes an item for each that leaves it; the final projection refuses a stash that got fuller.
        int stashLimit = Math.Max(catalog.StashCapacity(candidate.Stash), applied.Inventory.Stash.Items.Count);
        foreach (SetItemParents move in moves.Values)
        {
            if (projection.FindPosition(move.ParentInstanceIds[0]) is not { WeaponId: null } target)
            {
                installs.Add(move);
                continue;
            }

            (InventoryArea source, OwnedItem item, string? weapon) = owned[move.ItemInstanceId];
            if (target.FrameAssetId is { } targetFrame && targetFrame != catalog.FrameAssetId(projection.Inventory.Loadout)
                || !projection.Allows(move.ParentInstanceIds[0], item.Type))
            {
                return null;
            }

            IReadOnlyList<OwnedItem> destination = InventoryAreas.Items(candidate, target.Area);
            OutpostPlace? place = target.HolderId is { } holder ? new OutpostPlace(item.InstanceId, holder, target.Index) : null;
            if (place is not null ? candidate.Outpost!.Places.Any(occupied => occupied.HolderId == place.HolderId && occupied.Slot == place.Slot)
                : target.Area == InventoryArea.Stash ? destination.Count >= stashLimit
                : InventoryAreas.UsesSlots(target.Area) ? destination.Any(occupied => occupied.Slot == target.Index) : destination.Count > 0)
            {
                return null;
            }

            // A mod's slot is its weapon's mod slot, so taking it out of the weapon always changes its position.
            bool changed = weapon is not null || source != target.Area || InventoryAreas.UsesSlots(source) && item.Slot != target.Index
                || place is not null && applied.Inventory.Outpost!.PlaceOf(item.InstanceId) != place;
            OwnedItem remaining = WithoutMovingMods(item);
            OwnedItem placed = changed ? remaining with
            {
                Slot = InventoryAreas.UsesSlots(target.Area) ? target.Index : null,
                ETag = etag,
                UpdatedAt = updatedAt,
            } : remaining;
            candidate = InventoryAreas.WithItems(candidate, target.Area, [.. destination, placed]);
            if (place is not null)
            {
                candidate = candidate with { Outpost = candidate.Outpost! with { Places = [.. candidate.Outpost.Places, place] } };
            }

            moved |= changed;
        }

        if (installs.Count == 0)
        {
            return candidate;
        }

        InventoryProjection weapons = InventoryProjection.ForOperations(catalog, userId, candidate);
        foreach (SetItemParents move in installs)
        {
            if (weapons.FindPosition(move.ParentInstanceIds[0]) is not { } target)
            {
                if (InventoryProjection.ForOperations(catalog, userId, applied.Inventory).FindPosition(move.ParentInstanceIds[0]) is { WeaponId: { } liftedWeapon }
                    && moves.ContainsKey(liftedWeapon))
                {
                    return null;
                }

                throw new InvalidDataException("Unknown inventory destination slot");
            }

            (_, OwnedItem mod, string? weapon) = owned[move.ItemInstanceId];
            bool changed = weapon != target.WeaponId || mod.Slot != target.Index;
            if (move.ItemInstanceId == target.WeaponId || !weapons.Allows(move.ParentInstanceIds[0], mod.Type)
                || Install(candidate, target, changed ? mod with { Slot = target.Index, ETag = etag, UpdatedAt = updatedAt } : mod) is not { } installed)
            {
                return null;
            }

            candidate = installed;
            moved |= changed;
        }

        return candidate;

        OwnedItem WithoutMovingMods(OwnedItem item) => item.Mods is { } mods && mods.Any(mod => moves.ContainsKey(mod.InstanceId))
            ? item.WithMods(mods.Where(mod => !moves.ContainsKey(mod.InstanceId))) : item;
    }

    // Installs a mod in the weapon mod slot at a position; null when the slot is taken.
    private static PlayerInventory? Install(PlayerInventory inventory, InventoryPosition target, OwnedItem mod)
    {
        IReadOnlyList<OwnedItem> items = InventoryAreas.Items(inventory, target.Area);
        return items.Single(item => item.InstanceId == target.WeaponId).Mods?.Any(installed => installed.Slot == target.Index) == true ? null
            : InventoryAreas.WithItems(inventory, target.Area,
                [.. items.Select(item => item.InstanceId == target.WeaponId ? item.WithMods([.. item.Mods ?? [], mod]) : item)]);
    }
}
