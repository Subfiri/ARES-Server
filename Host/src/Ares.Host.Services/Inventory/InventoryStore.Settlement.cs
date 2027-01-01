using System.Text.Json.Nodes;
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
    /// to <see cref="LevelTracks.MaximumAmount"/> in total), its progress on quests, what it unlocked in the Codex and what it counted, completes the quests that complete themselves, counts the raid, gives Scrappy what he found meanwhile, keeps the stash and releases
    /// the reservation in one save. Brought items that are unchanged and in the same place keep their version, and so do
    /// mods still in the same slot of the same weapon; changed, moved and new items are stamped with the new revision.
    /// Releasing the reservation in the same save makes a repeated result a no-op. A returned loadout that holds more than the
    /// player brought settles as a lost raid: refused, it would keep the reservation until that runs out, which gives back
    /// everything they brought. The onboarding raid only puts what the player extracted with into the stash.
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

            InventoryReservation reservation = _database.ReadReservation(Catalog, _userId, result.TicketId)!;
            if (result.Revision != reservation.Loadout.Revision)
            {
                throw new InvalidDataException("The raid result does not match the reserved loadout revision");
            }

            if (reservation.IsOnboarding)
            {
                return SettleOnboarding(result, now);
            }

            if (reservation.IsFreeLoadout)
            {
                return SettleFreeLoadout(result, now);
            }

            HashSet<string> stashIds = _state.Stash.Items.Select(item => item.InstanceId).ToHashSet(StringComparer.Ordinal);
            Dictionary<string, (InventoryArea Area, OwnedItem Item)> brought = Enum.GetValues<InventoryArea>()
                .Where(area => area is not (InventoryArea.Stash or InventoryArea.Wallet or InventoryArea.Outpost))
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
                        Settled(mod.Item, mod.Slot, broughtMods.FirstOrDefault(installed => installed.InstanceId == mod.Item.InstanceId)))) with
                {
                    Skin = CarriedSkin(carried, known ? previous.Item.Skin : null, etag, updatedAt),
                };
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
                Experience = _state.Experience + Math.Min(result.Experience, LevelTracks.MaximumAmount - _state.Experience),
                RaidsPlayed = Math.Min(_state.KnownRaidsPlayed + 1, LevelTracks.MaximumAmount),
                RaidsExtracted = result.Outcome == RaidOutcomes.Extracted ? Math.Min(_state.KnownRaidsExtracted + 1, LevelTracks.MaximumAmount) : _state.RaidsExtracted,
                Scrappy = _state.Scrappy is { } scrappy ? _rules.AfterRaid(scrappy, result.Seconds, result.Outcome == RaidOutcomes.Extracted, now.ToUnixTimeSeconds()) : null,
                Quests = Catalog.QuestBook.WithProgress(_state.Quests, result.Quests, etag, updatedAt),
            };
            foreach ((InventoryArea area, List<OwnedItem> items) in placed)
            {
                candidate = InventoryAreas.WithItems(candidate, area, items);
            }

            SaveSettled(WithRaid(_rules.FinishDoneQuests(WithFittingSafePockets(candidate, etag, updatedAt), etag, updatedAt), result, now), result, now);
            return lost ? RaidSettlement.SavedAsLost : RaidSettlement.Saved;

            // A record that came home, in its slot, without mods and skin; it keeps the version of the brought item it equals.
            OwnedItem Settled(InventoryItem record, int? slot, OwnedItem? before)
            {
                OwnedItem settled = new(record.InstanceId, Catalog.TechnicalName(record.GameAssetId), record.Amount, record.Durability, record.MaxDurability,
                    etag, updatedAt)
                {
                    Slot = slot,
                };
                return before is not null && before with { Mods = null, Skin = null } is { } unchanged
                    && unchanged == settled with { ETag = unchanged.ETag, UpdatedAt = unchanged.UpdatedAt }
                    ? unchanged : settled;
            }
        }
    }

    // The skin of an item that came home; it keeps its version when it is the one the item wore before. One the item cannot
    // wear is left out, but one the raid was never told of, because the game data has lost it, stays on the item (see
    // OwnedItem.Skin).
    private OwnedSkin? CarriedSkin(CarriedItem carried, OwnedSkin? before, string etag, long updatedAt) =>
        carried.Skin is null && before is not null && !Catalog.Items.Skins.Allows(carried.Item.GameAssetId, before.AssetId) ? before
        : carried.Skin is not { } skin || !Catalog.Items.Skins.Allows(carried.Item.GameAssetId, skin.GameAssetId) ? null
        : before is not null && before.InstanceId == skin.InstanceId && before.AssetId == skin.GameAssetId ? before
        : new OwnedSkin(skin.InstanceId, skin.GameAssetId, etag, updatedAt);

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

    // Settles the onboarding raid, which is none of the player's raids: they keep what they extracted with and nothing else changes, so no
    // round, experience, quest progress or find of Scrappy's. Plugins are not asked, because to them every result is one of a raid.
    private RaidSettlement SettleOnboarding(RaidResult result, DateTimeOffset now)
    {
        long revision = checked(_state.Revision + 1);
        PlayerStash stash = StashWithExtracted(result, ItemETag(revision), now.ToUnixTimeMilliseconds(), out int lost);
        PlayerInventory settled = _state with { Revision = revision, Stash = stash, RaidTicketId = null };
        Save(settled, ProjectSettled(settled, settled.Stash));
        LogLostLoot(lost);
        return RaidSettlement.Saved;
    }

    private void LogLostLoot(int stacks)
    {
        if (stacks > 0)
        {
            _log?.Write(new JsonObject { ["player_data"] = "loot_without_room", ["player"] = _userId, ["stacks_lost"] = stacks });
        }
    }

    // The projection of an inventory after a raid, whose stash may hold as many items as the settled one: a result is never refused for them.
    private InventoryProjection ProjectSettled(PlayerInventory inventory, PlayerStash settled) =>
        InventoryProjection.Create(Catalog, _userId, inventory, settled.Items.Count);

    // The stash after a raid the equipped loadout stayed home from. Unless the player extracted, it is left untouched.
    // Guess: on extraction, carried items go to the stash while it has free slots, and the rest is lost. A stash with more items than slots
    // got there by a reward or a smaller size, and keeps them up to as many as the largest stash has slots.
    private PlayerStash StashWithExtracted(RaidResult result, string etag, long updatedAt, out int lost)
    {
        lost = 0;
        PlayerStash stash = _state.Stash;
        if (result is not { Outcome: RaidOutcomes.Extracted, Items.Count: > 0 })
        {
            return stash;
        }

        HashSet<string> stashIds = stash.Items.Select(item => item.InstanceId).ToHashSet(StringComparer.Ordinal);
        int slots = Catalog.Capacity(_state, InventoryArea.Stash);
        int remaining = Math.Max(0, (stash.Items.Count > slots ? Catalog.LargestStashCapacity : slots) - stash.Items.Count);
        List<OwnedItem> added = [];
        foreach (CarriedItem carried in result.Items)
        {
            if (stashIds.Contains(carried.Item.InstanceId))
            {
                throw new InvalidDataException("A carried item has the id of a stash item");
            }

            if (added.Count >= remaining)
            {
                lost++;
                continue;
            }

            OwnedItem item = new OwnedItem(carried.Item.InstanceId, Catalog.TechnicalName(carried.Item.GameAssetId),
                    carried.Item.Amount, carried.Item.Durability, carried.Item.MaxDurability, etag, updatedAt)
                .WithMods(carried.Mods.Select(mod =>
                    new OwnedItem(mod.Item.InstanceId, Catalog.TechnicalName(mod.Item.GameAssetId),
                        mod.Item.Amount, mod.Item.Durability, mod.Item.MaxDurability, etag, updatedAt)
                    {
                        Slot = mod.Slot,
                    })) with
            {
                Skin = CarriedSkin(carried, null, etag, updatedAt),
            };
            added.Add(item);
        }

        return stash with { Items = [.. stash.Items, .. added] };
    }

    // Free-loadout settlement: never modifies or consumes the player's main equipped loadout.
    private RaidSettlement SettleFreeLoadout(RaidResult result, DateTimeOffset now)
    {
        long revision = checked(_state.Revision + 1);
        string etag = ItemETag(revision);
        long updatedAt = now.ToUnixTimeMilliseconds();
        PlayerInventory candidate = _state with
        {
            Revision = revision,
            Stash = StashWithExtracted(result, etag, updatedAt, out int lost),
            RaidTicketId = null,
            Experience = _state.Experience + Math.Min(result.Experience, LevelTracks.MaximumAmount - _state.Experience),
            RaidsPlayed = Math.Min(_state.KnownRaidsPlayed + 1, LevelTracks.MaximumAmount),
            RaidsExtracted = result.Outcome == RaidOutcomes.Extracted ? Math.Min(_state.KnownRaidsExtracted + 1, LevelTracks.MaximumAmount) : _state.RaidsExtracted,
            Scrappy = _state.Scrappy is { } scrappy ? _rules.AfterRaid(scrappy, result.Seconds, result.Outcome == RaidOutcomes.Extracted, now.ToUnixTimeSeconds()) : null,
            Quests = Catalog.QuestBook.WithProgress(_state.Quests, result.Quests, etag, updatedAt),
        };
        SaveSettled(WithRaid(_rules.FinishDoneQuests(candidate, etag, updatedAt), result, now), result, now);
        LogLostLoot(lost);
        return RaidSettlement.Saved;
    }

    // Saves a settled inventory with the feats, the quests of projects and the Trials the raid got further, and what plugins change in it. A result that Host refuses is refused before
    // they are asked, and a change of theirs that Host could not save is left out, so they never keep the player from getting the result.
    private void SaveSettled(PlayerInventory inventory, RaidResult result, DateTimeOffset now)
    {
        inventory = Catalog.Feats.Enabled ? _rules.WithFeatProgress(inventory, result.Quests, ItemETag(inventory.Revision), now.ToUnixTimeMilliseconds()) : inventory;
        inventory = Catalog.Projects.Enabled ? _rules.WithProjectProgress(inventory, result.Quests, ItemETag(inventory.Revision), now.ToUnixTimeMilliseconds()) : inventory;
        inventory = Catalog.Trials.Enabled && result.Outcome == RaidOutcomes.Extracted
            ? _rules.WithTrialProgress(inventory, _userId, TrialPlayers(), result.Quests, ItemETag(inventory.Revision), now.ToUnixTimeMilliseconds(), now.ToUnixTimeSeconds()) : inventory;
        InventoryProjection projection = ProjectSettled(inventory, inventory.Stash);
        PlayerInventory settled = _plugins?.ChangeSettledInventory(inventory, result, changed =>
        {
            PlayerInventory complete = WithLayout(changed with
            {
                Revision = inventory.Revision,
                RaidTicketId = null,
                OperationReceipts = inventory.OperationReceipts,
                Messages = inventory.Messages,
            }, now);
            InventoryProjection changedProjection = ProjectSettled(complete, inventory.Stash);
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
