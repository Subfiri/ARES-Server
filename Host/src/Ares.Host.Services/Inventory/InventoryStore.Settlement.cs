using Ares.Common.Game.Inventory;
using Ares.Host.Services.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>What <see cref="InventoryStore.Settle"/> did with a raid result.</summary>
public enum RaidSettlement
{
    /// <summary>The carried items replaced the reserved loadout and the reservation was released.</summary>
    Saved,

    /// <summary>
    /// A returned loadout held more than the player brought, so it was settled as a lost raid: only the Safe Pocket items
    /// replaced the reserved loadout. The reservation was released.
    /// </summary>
    SavedAsLost,

    /// <summary>The inventory is not reserved for the result's ticket, because it was settled or released before. Nothing changed.</summary>
    NotReserved,
}

public sealed partial class InventoryStore
{
    /// <summary>
    /// Replaces the reserved loadout with what the player carried home (after <see cref="RaidOutcomes.Returned"/> only items of
    /// that loadout), adds the raid's experience whatever its outcome (up
    /// to <see cref="LevelTracks.MaximumAmount"/> in total) and its progress on quests, counts the raid, gives Scrappy what he found meanwhile, keeps the stash and releases
    /// the reservation in one save. Brought items that are unchanged and in the same place keep their version, and so do
    /// mods still in the same slot of the same weapon; changed, moved and new items are stamped with the new revision.
    /// Releasing the reservation in the same save makes a repeated result a no-op. A returned loadout that holds more than the
    /// player brought settles as a lost raid: refused, it would keep the reservation until that runs out, which gives back
    /// everything they brought.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The result is malformed, stale, belongs to another player or does not fit the inventory. Nothing is
    /// saved and the reservation is kept.
    /// </exception>
    public RaidSettlement Settle(RaidResult result, DateTimeOffset now)
    {
        RaidResults.Validate(result);
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId != result.TicketId)
            {
                return RaidSettlement.NotReserved;
            }

            if (result.UserId != _userId)
            {
                throw new InvalidDataException("The raid result belongs to another player");
            }

            InventoryReservation reservation = _database.ReadReservation(Catalog, _userId, result.TicketId)
                ?? throw new InvalidDataException($"Reservation {result.TicketId} is missing for player {_userId}");
            if (result.Revision != reservation.Loadout.Revision)
            {
                throw new InvalidDataException("The raid result does not match the reserved loadout revision");
            }

            if (reservation.IsFreeLoadout)
            {
                return SettleFreeLoadout(result, now);
            }

            HashSet<string> stashIds = _state.Stash.Items.Select(item => item.InstanceId).ToHashSet(StringComparer.Ordinal);
            Dictionary<string, (InventoryArea Area, OwnedItem Item)> brought = Enum.GetValues<InventoryArea>()
                .Where(area => area is not (InventoryArea.Stash or InventoryArea.Wallet))
                .SelectMany(area => InventoryAreas.Items(_state, area).Select(item => (Area: area, Item: item)))
                .ToDictionary(entry => entry.Item.InstanceId, StringComparer.Ordinal);
            bool lost = result.Outcome == RaidOutcomes.Returned && HoldsMore(result.Items, brought.Values.Select(entry => entry.Item));

            long revision = checked(_state.Revision + 1);
            string etag = ItemETag(revision);
            long updatedAt = now.ToUnixTimeMilliseconds();
            Dictionary<InventoryArea, List<OwnedItem>> placed = [];
            foreach (CarriedItem carried in result.Items.Where(item => !lost || item.Place == CarriedPlaces.SafePockets))
            {
                if (stashIds.Contains(carried.Item.InstanceId))
                {
                    throw new InvalidDataException("A carried item has the id of a stash item");
                }

                InventoryArea area = CarriedArea(carried.Place);
                bool known = brought.TryGetValue(carried.Item.InstanceId, out (InventoryArea Area, OwnedItem Item) previous);
                IReadOnlyList<OwnedItem> broughtMods = known && previous.Item.Mods is { } mods ? mods : [];
                OwnedItem item = Settled(carried.Item, InventoryAreas.UsesSlots(area) ? carried.Slot : null, known && previous.Area == area ? previous.Item : null)
                    .WithMods(carried.Mods.Select(mod =>
                        Settled(mod.Item, mod.Slot, broughtMods.FirstOrDefault(installed => installed.InstanceId == mod.Item.InstanceId))));
                if (!placed.TryGetValue(area, out List<OwnedItem>? items))
                {
                    placed[area] = items = [];
                }

                items.Add(item);
            }

            PlayerInventory candidate = _state with
            {
                Revision = revision,
                Loadout = PlayerInventory.Empty.Loadout,
                RaidTicketId = null,
                Experience = _state.Experience + Math.Clamp(result.Experience, 0, Math.Max(0, LevelTracks.MaximumAmount - _state.Experience)),
                RaidsPlayed = Math.Min(_state.KnownRaidsPlayed + 1, LevelTracks.MaximumAmount),
                RaidsExtracted = result.Outcome == RaidOutcomes.Extracted ? Math.Min(_state.KnownRaidsExtracted + 1, LevelTracks.MaximumAmount) : _state.RaidsExtracted,
                Scrappy = _state.Scrappy is { } scrappy ? _rules.AfterRaid(scrappy, result.Seconds, result.Outcome == RaidOutcomes.Extracted, now.ToUnixTimeSeconds()) : null,
                Quests = Catalog.QuestBook.WithProgress(_state.Quests, result.Quests, etag, updatedAt),
            };
            foreach ((InventoryArea area, List<OwnedItem> items) in placed)
            {
                candidate = InventoryAreas.WithItems(candidate, area, items);
            }

            SaveSettled(WithFittingSafePockets(candidate, etag, updatedAt), result, now);
            return lost ? RaidSettlement.SavedAsLost : RaidSettlement.Saved;

            // A record that came home, in its slot and without mods; it keeps the version of the brought item it equals.
            OwnedItem Settled(InventoryItem record, int? slot, OwnedItem? before)
            {
                OwnedItem settled = new(record.InstanceId, Catalog.TechnicalName(record.GameAssetId), record.Amount, record.Durability, record.MaxDurability,
                    etag, updatedAt)
                {
                    Slot = slot,
                };
                return before?.WithMods([]) is { } unchanged && unchanged == settled with { ETag = unchanged.ETag, UpdatedAt = unchanged.UpdatedAt }
                    ? unchanged : settled;
            }
        }
    }

    // Safe Pocket items come home even from a lost raid, but the augment that gave the pockets does not, and the frame without
    // it has fewer. Refusing the result would give back everything the player brought. Guess: an item without a pocket goes to
    // a free one, then to the stash, and with a full stash to the backpack. One that fits nowhere stays for Save to refuse.
    private PlayerInventory WithFittingSafePockets(PlayerInventory inventory, string etag, long updatedAt)
    {
        int pockets = Catalog.Capacity(inventory, InventoryArea.SafePockets);
        List<OwnedItem> safe = [.. inventory.Loadout.SafePockets.Items.Where(item => item.Slot < pockets)];
        OwnedItem[] homeless = [.. inventory.Loadout.SafePockets.Items.Where(item => item.Slot >= pockets).OrderBy(item => item.Slot)];
        if (homeless.Length == 0)
        {
            return inventory;
        }

        List<OwnedItem> stash = [.. inventory.Stash.Items];
        List<OwnedItem> backpack = [.. inventory.Loadout.Backpack.Items];
        int stashSlots = Catalog.Capacity(inventory, InventoryArea.Stash);
        int backpackSlots = Catalog.Capacity(inventory, InventoryArea.Backpack);
        foreach (OwnedItem item in homeless)
        {
            OwnedItem moved = item with { Slot = null, ETag = etag, UpdatedAt = updatedAt };
            if (FreeSlot(safe, pockets) is { } pocket)
            {
                safe.Add(moved with { Slot = pocket });
            }
            else if (stash.Count < stashSlots)
            {
                stash.Add(moved);
            }
            else if (FreeSlot(backpack, backpackSlots) is { } slot)
            {
                backpack.Add(moved with { Slot = slot });
            }
            else
            {
                safe.Add(item);
            }
        }

        return inventory with
        {
            Stash = inventory.Stash with { Items = stash },
            Loadout = inventory.Loadout with { SafePockets = new PlayerItemContainer(safe), Backpack = new PlayerItemContainer(backpack) },
        };

        static int? FreeSlot(List<OwnedItem> items, int slots) =>
            Enumerable.Range(0, slots).Where(slot => items.All(item => item.Slot != slot)).Select(slot => (int?)slot).FirstOrDefault();
    }

    // Free-loadout settlement: never modifies or consumes the player's main equipped loadout.
    // On death/loss/returned, the main stash is also left untouched.
    // Guess: on extraction, carried items go to the stash while it has free slots, and the rest is lost.
    private RaidSettlement SettleFreeLoadout(RaidResult result, DateTimeOffset now)
    {
        long revision = checked(_state.Revision + 1);
        string etag = ItemETag(revision);
        long updatedAt = now.ToUnixTimeMilliseconds();
        PlayerStash stash = _state.Stash;

        if (result is { Outcome: RaidOutcomes.Extracted, Items.Count: > 0 })
        {
            HashSet<string> stashIds = stash.Items.Select(item => item.InstanceId).ToHashSet(StringComparer.Ordinal);
            int remaining = Math.Max(0, Catalog.Capacity(_state, InventoryArea.Stash) - stash.Items.Count);
            List<OwnedItem> added = [];
            foreach (CarriedItem carried in result.Items)
            {
                if (stashIds.Contains(carried.Item.InstanceId))
                {
                    throw new InvalidDataException("A carried item has the id of a stash item");
                }

                if (added.Count >= remaining)
                {
                    continue;
                }

                OwnedItem item = new OwnedItem(carried.Item.InstanceId, Catalog.TechnicalName(carried.Item.GameAssetId),
                        carried.Item.Amount, carried.Item.Durability, carried.Item.MaxDurability, etag, updatedAt)
                    .WithMods(carried.Mods.Select(mod =>
                        new OwnedItem(mod.Item.InstanceId, Catalog.TechnicalName(mod.Item.GameAssetId),
                            mod.Item.Amount, mod.Item.Durability, mod.Item.MaxDurability, etag, updatedAt)
                        {
                            Slot = mod.Slot,
                        }));
                added.Add(item);
            }

            stash = stash with { Items = [.. stash.Items, .. added] };
        }

        PlayerInventory candidate = _state with
        {
            Revision = revision,
            Stash = stash,
            RaidTicketId = null,
            Experience = _state.Experience + Math.Clamp(result.Experience, 0, Math.Max(0, LevelTracks.MaximumAmount - _state.Experience)),
            RaidsPlayed = Math.Min(_state.KnownRaidsPlayed + 1, LevelTracks.MaximumAmount),
            RaidsExtracted = result.Outcome == RaidOutcomes.Extracted ? Math.Min(_state.KnownRaidsExtracted + 1, LevelTracks.MaximumAmount) : _state.RaidsExtracted,
            Scrappy = _state.Scrappy is { } scrappy ? _rules.AfterRaid(scrappy, result.Seconds, result.Outcome == RaidOutcomes.Extracted, now.ToUnixTimeSeconds()) : null,
            Quests = Catalog.QuestBook.WithProgress(_state.Quests, result.Quests, etag, updatedAt),
        };
        SaveSettled(candidate, result, now);
        return RaidSettlement.Saved;
    }

    // Saves a settled inventory with what plugins change in it. A result that Host refuses is refused before they are asked, and a change of
    // theirs that Host could not save is left out, so they never keep the player from getting the result.
    private void SaveSettled(PlayerInventory inventory, RaidResult result, DateTimeOffset now)
    {
        InventoryProjection projection = InventoryProjection.Create(Catalog, _userId, inventory);
        PlayerInventory settled = _plugins?.ChangeSettledInventory(inventory, result, changed =>
        {
            PlayerInventory complete = WithLayout(changed with
            {
                Revision = inventory.Revision,
                RaidTicketId = null,
                OperationReceipts = inventory.OperationReceipts,
            }, now);
            InventoryProjection changedProjection = InventoryProjection.Create(Catalog, _userId, complete);
            _ = Serialize(complete);
            projection = changedProjection;
            return complete;
        }) ?? inventory;
        Save(settled, projection);
    }

    // Whether carried items hold more of any item type than the brought ones, mods included on both sides: a mod may have
    // left its gun and a stack may have been split, so the types are counted and not the single items. Safe Pocket items may be
    // found ones, as after a lost raid: there only the brought ones count, and none is too many.
    private bool HoldsMore(IReadOnlyList<CarriedItem> carried, IEnumerable<OwnedItem> brought)
    {
        Dictionary<string, long> left = new(StringComparer.Ordinal);
        HashSet<string> broughtIds = new(StringComparer.Ordinal);
        foreach (OwnedItem item in brought.SelectMany(item => (IEnumerable<OwnedItem>)[item, .. item.Mods ?? []]))
        {
            left[item.Type] = left.GetValueOrDefault(item.Type) + item.Quantity;
            broughtIds.Add(item.InstanceId);
        }

        foreach (InventoryItem item in Records(safe: true).Where(item => broughtIds.Contains(item.InstanceId)))
        {
            string name = Catalog.TechnicalName(item.GameAssetId);
            left[name] = Math.Max(0, left.GetValueOrDefault(name) - item.Amount);
        }

        foreach (InventoryItem item in Records(safe: false))
        {
            string name = Catalog.TechnicalName(item.GameAssetId);
            left[name] = left.GetValueOrDefault(name) - item.Amount;
        }

        return left.Values.Any(amount => amount < 0);

        IEnumerable<InventoryItem> Records(bool safe) => carried.Where(item => item.Place == CarriedPlaces.SafePockets == safe)
            .SelectMany(item => (IEnumerable<InventoryItem>)[item.Item, .. item.Mods.Select(mod => mod.Item)]);
    }

    private static InventoryArea CarriedArea(string place) => place switch
    {
        CarriedPlaces.Augment => InventoryArea.Augment,
        CarriedPlaces.Shield => InventoryArea.Shield,
        CarriedPlaces.MainWeapon => InventoryArea.MainWeapon,
        CarriedPlaces.SecondaryWeapon => InventoryArea.SecondaryWeapon,
        CarriedPlaces.Backpack => InventoryArea.Backpack,
        CarriedPlaces.QuickUse => InventoryArea.QuickUse,
        CarriedPlaces.SafePockets => InventoryArea.SafePockets,
        CarriedPlaces.Auxiliary => InventoryArea.Auxiliary,
        _ => throw new InvalidDataException("Invalid carried item place"),
    };
}
