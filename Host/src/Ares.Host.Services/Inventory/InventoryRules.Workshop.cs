using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>
    /// Makes the player own an unlock, or a station in the first free slot of the workshop. Returns null with the reason when
    /// the player has it already, buys more than one, or the workshop has no free slot.
    /// </summary>
    internal PlayerInventory? GiveOnce(PlayerInventory inventory, OfferRewardedItem reward, long times, out string rejection)
    {
        rejection = "already_owned";
        if (reward.Amount != 1 || times != 1)
        {
            return null;
        }

        if (catalog.IsUnlock(reward.GameAssetId))
        {
            return inventory.Unlocks.Contains(reward.GameAssetId) ? null : inventory with { Unlocks = [.. inventory.Unlocks, reward.GameAssetId] };
        }

        if (inventory.Workshop is not { } workshop || Station(workshop, reward.GameAssetId) is not null)
        {
            return null;
        }

        // The Outpost has a place for every station; the client says which.
        if (inventory.Outpost is not null)
        {
            return inventory with { Workshop = new PlayerWorkshop([.. workshop.Stations, new PlayerStation(reward.GameAssetId, workshop.Stations.Select(station => station.Slot).DefaultIfEmpty(-1).Max() + 1)]) };
        }

        // With a fixed order the saved slot only has to be free: the order decides where the station stands, if it does.
        rejection = "workshop_full";
        bool ordered = catalog.Workshop.StationOrder.Count > 0;
        if (ordered && catalog.Workshop.ShownSlot(reward.GameAssetId, 0) < 0)
        {
            return null;
        }

        int slot = Enumerable.Range(0, ordered ? workshop.Stations.Count + 1 : catalog.Workshop.StationSlots).FirstOrDefault(index => workshop.Stations.All(station => station.Slot != index), -1);
        return slot < 0 ? null
            : inventory with { Workshop = new PlayerWorkshop([.. workshop.Stations, new PlayerStation(reward.GameAssetId, slot)]) };
    }

    /// <summary>
    /// Upgrades an item, the stash container, the Bonus stash container, Scrappy or a workshop station into the requested
    /// upgrade, or its default one, paid like an offer. The upgraded item keeps its identity, place, contents and condition.
    /// Returns null with the reason when the item has no such upgrade, the player lacks what it requires or cannot pay.
    /// </summary>
    private PlayerInventory? Upgrade(PlayerInventory inventory, UpgradeItem upgrade, IReadOnlyDictionary<string, InventoryItem> before,
        HashSet<string> consumed, string etag, long updatedAt, out string rejection)
    {
        rejection = "item_not_upgradable";
        if (Find(inventory, upgrade.ItemInstanceId) is var (_, owned))
        {
            // The payment may take stacks away, never the item itself.
            if (owned.Quantity != 1 || PayUpgrade(catalog.AssetId(owned.Type), out rejection) is not var (afterItem, item)
                || Find(afterItem, upgrade.ItemInstanceId) is not var (area, upgraded))
            {
                return null;
            }

            rejection = "stash_full";
            return Become(afterItem, area, upgraded, item, etag, updatedAt);
        }

        if (!before.TryGetValue(upgrade.ItemInstanceId, out InventoryItem? node))
        {
            return null;
        }

        if (node.GameAssetId == inventory.Stash.ContainerAssetId)
        {
            return PayUpgrade(node.GameAssetId, out rejection) is var (paid, next) ? paid with { Stash = paid.Stash with { ContainerAssetId = next } } : null;
        }

        if (node.GameAssetId == inventory.Stash.BonusContainerAssetId)
        {
            return PayUpgrade(node.GameAssetId, out rejection) is var (paid, next) ? paid with { Stash = paid.Stash with { BonusContainerAssetId = next } } : null;
        }

        if (inventory.Scrappy is { } scrappy && node.GameAssetId == scrappy.Level)
        {
            return PayUpgrade(node.GameAssetId, out rejection) is var (paid, next) ? paid with { Scrappy = scrappy.At(catalog.Scrappy, next) } : null;
        }

        if (inventory.Workshop is not { } workshop)
        {
            return null;
        }

        return catalog.Workshop.IsStation(node.GameAssetId) && Station(workshop, node.GameAssetId) is { } station
            && PayUpgrade(station.AssetId, out rejection) is var (bought, level)
            ? bought with { Workshop = new PlayerWorkshop([.. workshop.Stations.Select(other => other == station ? station with { AssetId = level } : other)]) }
            : null;

        // The inventory after paying the chosen upgrade of an asset, and what the asset becomes.
        (PlayerInventory Inventory, long Next)? PayUpgrade(long assetId, out string reason)
        {
            reason = "item_not_upgradable";
            if (catalog.Upgrades(assetId).FirstOrDefault(option => option.NextItemGameAssetId != 0
                    && (upgrade.TargetItemGameAssetId == 0 || upgrade.TargetItemGameAssetId == option.NextItemGameAssetId)) is not { } description)
            {
                return null;
            }

            reason = "upgrade_requirements_not_met";
            if (description.Requirements.ItemRequirements.Any(required => Owned(inventory, required.GameAssetId) < required.Amount))
            {
                return null;
            }

            if (PayCost(inventory, description.Cost, 1, upgrade.Payment?.Items, consumed, etag, updatedAt) is not { } paid)
            {
                reason = "upgrade_cost_not_met";
                return null;
            }

            return (paid, description.NextItemGameAssetId);
        }
    }

    /// <summary>
    /// Repairs an item <see cref="RepairItem.Times"/> times, each paid like an offer. The durability never exceeds the item's
    /// maximum. Returns null with the reason when the item has no repair or no damage, the player cannot pay, or the stash
    /// has no room for the mods of a weapon paid with.
    /// </summary>
    private PlayerInventory? Repair(PlayerInventory inventory, RepairItem repair, HashSet<string> consumed, string etag, long updatedAt, out string rejection)
    {
        rejection = "item_not_repairable";
        if (Find(inventory, repair.ItemInstanceId) is not var (_, item) || !double.IsFinite(item.Durability) || item.Durability >= item.MaxDurability
            || catalog.Repair(catalog.AssetId(item.Type)) is not { } description)
        {
            return null;
        }

        ItemAssetAmount[] cost = [.. description.CostPackage.CostItems.Select(price => new ItemAssetAmount(price.GameAssetId, price.Amount))];
        if (PayCost(inventory, new ItemAmountsOfferCost(cost), repair.Times, repair.Payment?.Items, consumed, etag, updatedAt) is not { } paid
            || Find(paid, repair.ItemInstanceId) is not var (area, damaged))
        {
            rejection = "repair_cost_not_met";
            return null;
        }

        double restored = description.DurabilityReward + (catalog.ExpeditionBook.Buff(inventory.Expeditions, updatedAt / 1000) is { } buff ? ExpeditionBook.More(buff.Repair) : 0);
        return Replace(paid, area, damaged.InstanceId, damaged with
        {
            Durability = Math.Min(damaged.MaxDurability, Math.Max(0, damaged.Durability) + restored * repair.Times),
            ETag = etag,
            UpdatedAt = updatedAt,
        });
    }

    /// <summary>
    /// Turns an owned item into another one. Its installed mods stay in the slots that still accept them, or move to a free
    /// slot that does; the others go to the stash. Its skin stays when the new item can wear it, and is gone otherwise. Returns
    /// null when the stash has no room for the mods.
    /// </summary>
    private PlayerInventory? Become(PlayerInventory inventory, InventoryArea area, OwnedItem item, long assetId, string etag, long updatedAt)
    {
        IReadOnlyList<long> slots = catalog.Items.ModSlots(assetId);
        List<OwnedItem> installed = [];
        List<OwnedItem> removed = [];
        foreach (OwnedItem mod in item.Mods ?? [])
        {
            int slot = Enumerable.Range(0, slots.Count).OrderBy(index => index == mod.Slot ? 0 : 1).FirstOrDefault(index => installed.All(other => other.Slot != index)
                && catalog.ByAsset[slots[index]].SlotConfig is SingleItemSlot single && single.AllowedSlotAssetIds.Contains(catalog.AssetId(mod.Type)), -1);
            if (slot < 0)
            {
                removed.Add(mod);
            }
            else
            {
                installed.Add(slot == mod.Slot ? mod : mod with { Slot = slot, ETag = etag, UpdatedAt = updatedAt });
            }
        }

        OwnedItem next = (item with
        {
            Type = catalog.TechnicalName(assetId),
            Skin = item.Skin is { } skin && catalog.Items.Skins.Allows(assetId, skin.AssetId) ? skin : null,
            ETag = etag,
            UpdatedAt = updatedAt,
        }).WithMods(installed);
        return StoreMods(Replace(inventory, area, item.InstanceId, next), removed, etag, updatedAt);
    }

    // The owned station that assetId is a level of, whatever its level; null when the player does not own it.
    private PlayerStation? Station(PlayerWorkshop workshop, long assetId) =>
        workshop.Stations.FirstOrDefault(station => catalog.Workshop.FirstLevel(station.AssetId) == catalog.Workshop.FirstLevel(assetId));
}
