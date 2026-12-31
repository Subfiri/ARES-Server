using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// An amplified research of the Research Station: the player accepts its quest there, raids get that done, and its reward is what
/// the offer that finishes the research asks for. The item of that offer is what the upgrades of weapons ask for.
/// </summary>
/// <param name="Quest">The quest, whose title the game shows as the research's name.</param>
/// <param name="Offer">The offer.</param>
/// <param name="Item">Asset id of the item that stands for the finished research.</param>
public sealed record AmplifiedResearch(QuestDefinition Quest, OfferDescription Offer, long Item)
{
    /// <summary>The research's name in the game, in English.</summary>
    public string Name => Quest.Description.Title;

    // The offers that ask for what a quest gives which completes itself, as the game's research screen matches them.
    internal static IReadOnlyList<AmplifiedResearch> Of(IReadOnlyList<QuestDefinition> quests, IReadOnlyList<OfferDescription> offers)
    {
        ILookup<long, QuestDefinition> byReward = quests.Where(quest => quest is { CompletesItself: true, IsHidden: false })
            .SelectMany(quest => quest.Description.CompleteRewardPackage.RewardedItems ?? [], (quest, reward) => (quest, reward.GameAssetId))
            .ToLookup(pair => pair.GameAssetId, pair => pair.quest);
        return
        [
            .. offers.Where(offer => offer is { RequiredItems.Count: 1, RewardPackage.RewardedItems.Count: 1 })
                .SelectMany(offer => byReward[offer.RequiredItems[0].ItemGameAssetId], (offer, quest) => new AmplifiedResearch(quest, offer, offer.RewardPackage.RewardedItems[0].GameAssetId)),
        ];
    }
}

/// <summary>How far a player is with a research, as the game's research screen shows it.</summary>
public enum ResearchStep
{
    /// <summary>Its quest is not accepted.</summary>
    NotStarted,

    /// <summary>Its quest is accepted.</summary>
    Quest,

    /// <summary>Its quest is completed, and its offer can be bought.</summary>
    Craft,

    /// <summary>The player has it.</summary>
    Completed,
}
