using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>
    /// Moves the player into the Outpost: the workshop's room goes, its stations are stored until the client says where they stand, and the
    /// first room comes with what stands in it. Returns null with the reason when they moved in already, or did not finish the project that
    /// leads there.
    /// </summary>
    private PlayerInventory? MoveIn(PlayerInventory inventory, out string rejection)
    {
        OutpostContent content = catalog.Outpost;
        rejection = "already_owned";
        if (inventory.Outpost is not null)
        {
            return null;
        }

        rejection = "offer_requirements_not_met";
        if (inventory.Workshop is null || content.Project != 0 && inventory.Projects?.Of(content.Project) is not { Completed: true })
        {
            return null;
        }

        IReadOnlyList<OfferRewardedItem> rewards = content.MoveIn.RewardPackage.RewardedItems;
        (OfferRewardedItem Reward, OutpostPiece Piece)[] pieces =
            [.. rewards.Where(reward => content.IsPiece(reward.GameAssetId)).Select(reward => (reward, new OutpostPiece(NewId(), reward.GameAssetId)))];
        Dictionary<string, string> named = pieces.Where(piece => piece.Reward.AliasInstanceId.Length > 0)
            .ToDictionary(piece => piece.Reward.AliasInstanceId, piece => piece.Piece.InstanceId, StringComparer.Ordinal);
        PlayerOutpost outpost = new([.. pieces.Select(piece => piece.Piece)],
        [
            .. pieces.SelectMany(piece => piece.Reward.Slots.Index().Where(slot => slot.Item.Length > 0)
                .Select(slot => new OutpostPlace(named[slot.Item], piece.Piece.InstanceId, slot.Index))),
        ], 0);
        rejection = "";
        return WithUnlocks(WithRoom(inventory with { Outpost = outpost }), rewards.Select(reward => reward.GameAssetId).Where(catalog.IsUnlock));
    }

    /// <summary>
    /// Buys a room or furniture into the slot the purchase names, or into storage without one. What only opens the offer, such as the unlock
    /// that pays for a room, is used up with it. Returns null with the reason when the player has no Outpost, or the slot does not take it.
    /// </summary>
    private PlayerInventory? Furnish(PlayerInventory inventory, OfferDescription offer, AcceptOffer purchase, IReadOnlyDictionary<string, InventoryItem> before,
        HashSet<string> consumed, string etag, long updatedAt, out string rejection)
    {
        rejection = "offer_requirements_not_met";
        if (inventory.Outpost is null)
        {
            return null;
        }

        rejection = "offer_cost_not_met";
        ILookup<bool, ItemAssetAmount> cost = ((ItemAmountsOfferCost)offer.Cost).ItemAmounts.ToLookup(price => catalog.IsUnlock(price.GameAssetId));
        if (cost[true].Any() && purchase.Times != 1 || Pay(inventory, [.. cost[false]], purchase.Times, NamedStacks(purchase) is [_, ..] named ? named : null, consumed, etag, updatedAt) is not { } paid)
        {
            return null;
        }

        rejection = "invalid_inventory_move";
        long asset = offer.RewardPackage.RewardedItems.First(reward => catalog.Outpost.IsPiece(reward.GameAssetId)).GameAssetId;
        OutpostPiece[] made = [.. Enumerable.Range(0, checked((int)purchase.Times)).Select(_ => new OutpostPiece(NewId(), asset))];
        // Items on furniture may have paid.
        PlayerOutpost outpost = paid.Outpost! with { Pieces = [.. paid.Outpost.Pieces, .. made] };
        if (purchase.SlotInstanceId is { Length: > 0 } slot)
        {
            // The slot is one of a piece the client knew before the batch.
            if (made.Length != 1 || before.Values.FirstOrDefault(item => item.Slots.Contains(slot)) is not { } holder
                || OutpostBranch.Put(catalog.Outpost, outpost, made[0].InstanceId, asset, holder.InstanceId, holder.Slots.ToList().IndexOf(slot)) is not { } placed)
            {
                return null;
            }

            outpost = placed;
        }
        else if (catalog.Outpost.IsRoom(asset))
        {
            return null;
        }

        rejection = "";
        PlayerInventory bought = paid with { Outpost = outpost, Unlocks = [.. paid.Unlocks.Except(cost[true].Select(price => price.GameAssetId))] };
        return catalog.Outpost.IsRoom(asset) ? WithRoom(bought) : bought;
    }

    // Takes a piece of furniture apart. What stood on it has no place then: furniture is stored, and the batch puts items in the stash. Rooms stay.
    private PlayerInventory? TakeApart(PlayerInventory inventory, OutpostPiece piece, string etag, long updatedAt, out string rejection)
    {
        rejection = "item_not_recyclable";
        if (catalog.Outpost.Recycled(piece.AssetId) is not { } package || inventory.Outpost is not { } outpost)
        {
            return null;
        }

        rejection = "stash_full";
        return Give(inventory with
        {
            Outpost = outpost with
            {
                Pieces = [.. outpost.Pieces.Where(other => other != piece)],
                Places = [.. outpost.Places.Where(place => place.InstanceId != piece.InstanceId && place.HolderId != piece.InstanceId)],
            },
        }, package, 1, etag, updatedAt);
    }

    // Counts one more room, and gives what the level it reaches gives.
    private PlayerInventory WithRoom(PlayerInventory inventory)
    {
        PlayerOutpost outpost = inventory.Outpost!;
        int rooms = outpost.Rooms + 1;
        return WithUnlocks(inventory with { Outpost = outpost with { Rooms = rooms } }, catalog.Outpost.Levels.Where(level => level.Rooms == rooms).SelectMany(level => level.Rewards));
    }

    private static PlayerInventory WithUnlocks(PlayerInventory inventory, IEnumerable<long> unlocks) => inventory with { Unlocks = [.. inventory.Unlocks.Union(unlocks)] };

    private static string NewId() => Guid.NewGuid().ToString("D");
}
