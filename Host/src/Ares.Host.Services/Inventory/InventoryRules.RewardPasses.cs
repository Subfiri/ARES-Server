using Ares.Common.Game.RewardPasses;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>
    /// Puts the points the player earned into the pass they chose, as many as it still takes; the rest waits for the next one. A player
    /// has every open pass.
    /// </summary>
    internal PlayerInventory FillRewardPass(PlayerInventory inventory, string etag, long updatedAt, long now)
    {
        long[] items = [.. catalog.RewardPassBook.Open(now).Select(open => open.FreeItem).Except(inventory.Unlocks)];
        PlayerInventory filled = items.Length == 0 ? inventory : inventory with { Unlocks = [.. inventory.Unlocks, .. items] };
        if (catalog.RewardPassBook.Active(inventory.RewardPasses, now) is not { } pass)
        {
            return filled;
        }

        if (inventory.RewardPasses?.Active != pass.BattlePassId)
        {
            filled = filled with { RewardPasses = new PlayerRewardPasses(pass.BattlePassId, inventory.RewardPasses?.Claimed ?? []) };
        }

        long points = catalog.RewardPassBook.Points[pass.BattlePassId];
        long from = catalog.RewardPassBook.PointsFrom;
        long moved = Math.Min(Owned(filled, from), RewardPassBook.Left(pass, filled.RewardPasses).Sum(entry => entry.Cost) - Owned(filled, points));
        return moved > 0 && Pay(filled, [new ItemAssetAmount(from, moved)], 1, null, [], etag, updatedAt) is { } paid
            && GiveCurrency(paid, points, moved, etag, updatedAt) is { } given ? given : filled;
    }

    /// <summary>
    /// Gives the rewards the player's points reach, level by level, and goes on with the next pass once one is done. A reward without
    /// room waits, with everything after it, and keeps its points.
    /// </summary>
    internal PlayerInventory ClaimRewardPass(PlayerInventory inventory, string etag, long updatedAt, long now)
    {
        while (true)
        {
            inventory = FillRewardPass(inventory, etag, updatedAt, now);
            if (catalog.RewardPassBook.Active(inventory.RewardPasses, now) is not { } pass)
            {
                return inventory;
            }

            long points = catalog.RewardPassBook.Points[pass.BattlePassId];
            foreach (RewardPassEntry entry in RewardPassBook.Left(pass, inventory.RewardPasses))
            {
                if (Pay(inventory, [new ItemAssetAmount(points, entry.Cost)], 1, null, [], etag, updatedAt) is not { } paid
                    || GiveQuestReward(paid, RewardPassBook.Package(entry), etag, updatedAt) is not { } given)
                {
                    return inventory;
                }

                inventory = given with { RewardPasses = given.RewardPasses! with { Claimed = [.. given.RewardPasses.Claimed, entry.EntryId] } };
            }
        }
    }
}
