using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>
    /// The inventory after a raid got the player's feats this far. Feats that are done are completed and give their reward at
    /// once, then the milestones the points of those reach.
    /// </summary>
    internal PlayerInventory WithFeatProgress(PlayerInventory inventory, IReadOnlyList<QuestProgress> progress, string etag, long updatedAt) =>
        inventory.Feats is not { } feats ? inventory
            : CompleteFeats(inventory with { Feats = feats with { Daily = catalog.FeatBook.WithProgress(feats.Daily, progress, etag, updatedAt) } }, null, etag, updatedAt);

    /// <summary>
    /// Completes the feats and milestones that are done, and the feat <paramref name="granted"/> whatever its goal. One whose
    /// reward has no room stays as it is.
    /// </summary>
    internal PlayerInventory CompleteFeats(PlayerInventory inventory, PlayerQuestState? granted, string etag, long updatedAt)
    {
        foreach (PlayerQuestState feat in inventory.Feats?.Daily ?? [])
        {
            if (CompleteFeat(inventory, feat, feat == granted, etag, updatedAt) is not var (rewarded, completed))
            {
                continue;
            }

            PlayerFeats feats = rewarded.Feats!;
            inventory = rewarded with { Feats = feats with { Daily = [.. feats.Daily.Select(other => other == feat ? completed : other)] } };
        }

        foreach (PlayerQuestState milestone in inventory.Feats?.Milestones ?? [])
        {
            if (CompleteFeat(inventory, milestone, granted: false, etag, updatedAt) is not var (rewarded, completed))
            {
                continue;
            }

            PlayerFeats feats = rewarded.Feats!;
            inventory = rewarded with { Feats = feats with { Milestones = [.. feats.Milestones.Select(other => other == milestone ? completed : other)] } };
        }

        return inventory;
    }

    /// <summary>Takes the points of the last week, which the milestones of the new one don't count.</summary>
    internal PlayerInventory WithoutWeeklyItems(PlayerInventory inventory) =>
        inventory with { Wallet = [.. inventory.Wallet.Where(item => !catalog.Feats.WeeklyItems.Contains(catalog.AssetId(item.Type)))] };

    // The client reads the amounts of a completed quest from the quest, not from what the player owns.
    private (PlayerInventory Inventory, PlayerQuestState Completed)? CompleteFeat(PlayerInventory inventory, PlayerQuestState feat, bool granted, string etag, long updatedAt)
    {
        if (feat.State != QuestStatuses.Accepted || catalog.FeatBook.Definition(feat.QuestId) is not { } quest
            || !granted && !quest.Root.IsDone(goal => QuestAmount(inventory, quest.Goals[goal], feat.Goals))
            || GiveQuestReward(inventory, quest.Description.CompleteRewardPackage, etag, updatedAt) is not { } rewarded)
        {
            return null;
        }

        QuestGoalAmount[] goals = [.. quest.Goals.Values.Where(goal => goal.Action is not null).Select(goal => new QuestGoalAmount(goal.Id, goal.Action!.Amount))];
        return (rewarded, new PlayerQuestState(feat.QuestId, QuestStatuses.Completed, goals, etag, updatedAt));
    }
}
