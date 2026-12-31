using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    /// <summary>The player's research points.</summary>
    public long ResearchPoints
    {
        get
        {
            lock (_lock)
            {
                Refresh();
                return _state.Wallet.FirstOrDefault(stack => stack.Type == ItemTechnicalNames.ResearchPoints)?.Quantity ?? 0;
            }
        }
    }

    /// <summary>Every amplified research, with how far the player is.</summary>
    public IReadOnlyList<(AmplifiedResearch Research, ResearchStep Step)> ResearchLines()
    {
        lock (_lock)
        {
            Refresh();
            return [.. Catalog.Researches.Select(research => (research, Step(research)))];
        }
    }

    /// <summary>Sets the player's research points from the local operator console.</summary>
    /// <param name="points">The new amount.</param>
    /// <param name="now">The time now.</param>
    /// <returns>Why it was refused, or null.</returns>
    public string? SetResearchPoints(long points, DateTimeOffset now)
    {
        if (!Catalog.IsCurrency(ItemTechnicalNames.ResearchPoints))
        {
            return "the content has no research points";
        }

        long most = Catalog.ByAsset[Catalog.AssetId(ItemTechnicalNames.ResearchPoints)].MaxAmount;
        return points < 0 || points > most ? $"the amount must be from 0 to {most}" : OperatorQuest(() =>
        {
            OwnedItem? owned = _state.Wallet.FirstOrDefault(stack => stack.Type == ItemTechnicalNames.ResearchPoints);
            if (points == (owned?.Quantity ?? 0))
            {
                return null;
            }

            long revision = checked(_state.Revision + 1);
            string etag = ItemETag(revision);
            long updatedAt = now.ToUnixTimeMilliseconds();
            OwnedItem stack = owned is null
                ? new OwnedItem(Guid.NewGuid().ToString("D"), ItemTechnicalNames.ResearchPoints, points, OwnedItem.FullDurability, OwnedItem.FullDurability, etag, updatedAt)
                : owned with { Quantity = points, ETag = etag, UpdatedAt = updatedAt };
            OwnedItem[] others = [.. _state.Wallet.Where(other => other.Type != ItemTechnicalNames.ResearchPoints)];
            Save(_state with { Revision = revision, Wallet = points == 0 ? others : [.. others, stack] });
            return null;
        });
    }

    /// <summary>
    /// Finishes a research from the local operator console, whatever its step: it completes the quest, gives what that and the
    /// offer give, and takes nothing.
    /// </summary>
    /// <param name="research">The research.</param>
    /// <param name="now">The time now.</param>
    /// <returns>Why it was refused, or null.</returns>
    public string? FinishResearch(AmplifiedResearch research, DateTimeOffset now) => OperatorQuest(() =>
    {
        ArgumentNullException.ThrowIfNull(research);
        if (Step(research) == ResearchStep.Completed)
        {
            return "the player has completed it already";
        }

        long revision = checked(_state.Revision + 1);
        string etag = ItemETag(revision);
        long updatedAt = now.ToUnixTimeMilliseconds();
        PlayerQuestState quest = Record(research.Quest) is { State: QuestStatuses.Completed } completed ? completed
            : new PlayerQuestState(research.Quest.Id, QuestStatuses.Completed, Counted(research.Quest), etag, updatedAt);
        if (_rules.GiveQuestReward(_state, research.Quest.Description.CompleteRewardPackage, etag, updatedAt) is not { } given
            || _rules.GiveQuestReward(given, new QuestRewardPackage(research.Offer.RewardPackage.RewardedItems), etag, updatedAt) is not { } rewarded)
        {
            return "the stash has no room for what it gives";
        }

        Save(rewarded with { Revision = revision, Quests = [.. _state.Quests.Where(state => state.QuestId != quest.QuestId), quest] });
        return null;
    });

    // Goes by the quest and not by its unlock item, as the game's screen does: older accounts own every unlock item.
    private ResearchStep Step(AmplifiedResearch research) =>
        _state.Unlocks.Contains(research.Item) ? ResearchStep.Completed : Record(research.Quest)?.State switch
        {
            QuestStatuses.Completed => ResearchStep.Craft,
            QuestStatuses.Accepted => ResearchStep.Quest,
            _ => ResearchStep.NotStarted,
        };
}
