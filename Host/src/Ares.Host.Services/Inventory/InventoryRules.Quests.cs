using Ares.Common.Game.Quests;
using Ares.Host.Services.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>How much of a goal is done: what raids counted, or for goals about owned items what the player owns, up to what the goal asks for.</summary>
    internal int QuestAmount(PlayerInventory inventory, QuestGoal goal, IReadOnlyList<QuestGoalAmount> counted) =>
        goal.Action is { CountsOwnedItems: true } action ? (int)Math.Min(Owned(inventory, action.Number(QuestParameters.Item)), action.Amount)
            : counted.FirstOrDefault(amount => amount.GoalId == goal.Id)?.Amount ?? 0;

    /// <summary>
    /// Takes the items of the <see cref="QuestActionTypes.Deliver"/> goals in <paramref name="goals"/>, stash first. Returns null
    /// when the player does not own them all, or the stash has no room for the mods of a weapon handed in (setting
    /// <paramref name="stashFull"/> to true in that case).
    /// </summary>
    internal PlayerInventory? HandIn(PlayerInventory inventory, IEnumerable<QuestGoal> goals, string etag, long updatedAt, out bool stashFull)
    {
        stashFull = false;
        ItemAssetAmount[] price = [.. goals.Select(goal => goal.Action).OfType<QuestAction>().Where(action => action.Type == QuestActionTypes.Deliver)
            .Select(action => new ItemAssetAmount(action.Number(QuestParameters.Item), action.Amount))];
        return price.Length == 0 ? inventory : Pay(inventory, price, 1, null, [], etag, updatedAt, out stashFull);
    }

    /// <summary>
    /// Gives what a quest gives: experience, up to the most an account can have; currencies into the wallet; cosmetics and
    /// unlocks unless the player has them already; everything else into the stash. What a reward names in its slots, such as the
    /// parts of an outfit, is a reward of its own. Returns null when the stash or the wallet has no room.
    /// </summary>
    internal PlayerInventory? GiveQuestReward(PlayerInventory inventory, QuestRewardPackage? package, string etag, long updatedAt)
    {
        List<OfferRewardedItem> items = [];
        foreach (OfferRewardedItem reward in package?.RewardedItems ?? [])
        {
            long asset = reward.GameAssetId;
            if (asset == catalog.Levels.ExperienceItemAssetId)
            {
                inventory = inventory with { Experience = inventory.Experience + Math.Clamp(reward.Amount, 0, Math.Max(0, LevelTracks.MaximumAmount - inventory.Experience)) };
            }
            else if (catalog.CosmeticReward(asset) is { } cosmetic)
            {
                CosmeticRules rules = catalog.CosmeticRules;
                inventory = inventory with { Cosmetics = rules.Grant(inventory.Cosmetics ?? rules.Initial, [cosmetic], out _) };
            }
            else if (catalog.IsUnlock(asset))
            {
                inventory = inventory.Unlocks.Contains(asset) ? inventory : inventory with { Unlocks = [.. inventory.Unlocks, asset] };
            }
            else
            {
                items.Add(reward);
            }
        }

        return Give(inventory, new OfferRewardPackage(items), 1, etag, updatedAt);
    }
}
