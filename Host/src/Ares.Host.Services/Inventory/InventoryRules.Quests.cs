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
    /// when the player does not own them all, or the stash has no room for the mods of a weapon handed in.
    /// </summary>
    internal PlayerInventory? HandIn(PlayerInventory inventory, IEnumerable<QuestGoal> goals, string etag, long updatedAt)
    {
        ItemAssetAmount[] price = [.. goals.Select(goal => goal.Action).OfType<QuestAction>().Where(action => action.Type == QuestActionTypes.Deliver)
            .Select(action => new ItemAssetAmount(action.Number(QuestParameters.Item), action.Amount))];
        return price.Length == 0 ? inventory : Pay(inventory, price, 1, null, [], etag, updatedAt);
    }

    /// <summary>
    /// Gives what a quest gives: experience, up to the most an account can have; currencies into the wallet; cosmetics and
    /// unlocks unless the player has them already; everything else into the stash. What a reward names in its slots, such as the
    /// parts of an outfit, is a reward of its own, but a weapon wears the skin it names. Returns null when the wallet has no room, or the
    /// stash unless <paramref name="overflow"/> is set. Quests, projects and Trials set it: the game tells the player nothing useful when one of
    /// them is refused, and shows the items a full stash has no slot for with a warning.
    /// </summary>
    internal PlayerInventory? GiveQuestReward(PlayerInventory inventory, QuestRewardPackage? package, string etag, long updatedAt, bool overflow = false)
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
            else if (package!.RewardedItems!.FirstOrDefault(item => item.AliasInstanceId.Length > 0 && reward.Slots.Contains(item.AliasInstanceId) && catalog.IsSkin(item.GameAssetId)) is { } skin)
            {
                if (Give(inventory, new OfferRewardPackage([reward]), 1, etag, updatedAt, overflow) is not { } given)
                {
                    return null;
                }

                HashSet<string> before = [.. inventory.Stash.Items.Select(item => item.InstanceId)];
                inventory = given with
                {
                    Stash = given.Stash with
                    {
                        Items = [.. given.Stash.Items.Select(item => before.Contains(item.InstanceId) ? item
                            : item with { Skin = new OwnedSkin(Guid.NewGuid().ToString("D"), skin.GameAssetId, etag, updatedAt) })],
                    },
                };
            }
            else if (!catalog.IsSkin(asset))
            {
                items.Add(reward);
            }
        }

        return Give(inventory, new OfferRewardPackage(items), 1, etag, updatedAt, overflow);
    }

    /// <summary>
    /// Completes the accepted quests that complete themselves (<see cref="QuestDefinition.CompletesItself"/>) and whose goals are
    /// done, and gives their rewards. One whose reward has no room in the wallet stays accepted until the next time.
    /// </summary>
    internal PlayerInventory FinishDoneQuests(PlayerInventory inventory, string etag, long updatedAt) =>
        catalog.Quests.Where(quest => quest.CompletesItself).Aggregate(inventory, (current, quest) => FinishDoneQuest(current, quest, etag, updatedAt));

    /// <summary>Like <see cref="FinishDoneQuests"/>, for one quest.</summary>
    internal PlayerInventory FinishDoneQuest(PlayerInventory inventory, QuestDefinition quest, string etag, long updatedAt)
    {
        if (!quest.CompletesItself || inventory.Quests.FirstOrDefault(saved => saved.QuestId == quest.Id && saved.State == QuestStatuses.Accepted) is not { } state)
        {
            return inventory;
        }

        PlayerQuestState shown = catalog.QuestBook.WithPassed(state, goal => QuestAmount(inventory, goal, state.Goals));
        if (!quest.Root.IsDone(goal => QuestAmount(inventory, quest.Goals[goal], shown.Goals))
            || GiveQuestReward(inventory, quest.Description.CompleteRewardPackage, etag, updatedAt, overflow: true) is not { } given)
        {
            return inventory;
        }

        PlayerQuestState completed = shown with { State = QuestStatuses.Completed, ETag = etag, UpdatedAt = updatedAt };
        return given with { Quests = [.. given.Quests.Select(saved => saved.QuestId == quest.Id ? completed : saved)] };
    }
}
