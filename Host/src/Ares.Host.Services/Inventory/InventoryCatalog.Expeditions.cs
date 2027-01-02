using Ares.Common.Game.Content;
using Ares.Common.Game.Expeditions;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <content>The Expeditions.</content>
public sealed partial class InventoryCatalog
{
    private const int MostDraws = 10;

    /// <summary>The Expeditions.</summary>
    internal ExpeditionContent Expeditions { get; }

    /// <summary>Where players are with the Expeditions.</summary>
    internal ExpeditionBook ExpeditionBook { get; }

    /// <summary>The recipe unlocks a player learns from a blueprint: those an offer of the workshop gives, which finishes no research, and nothing else does.</summary>
    internal IReadOnlySet<long> Blueprints { get; }

    /// <summary>The Expedition stash slot, the root holding the container of the player's departures; zero for none.</summary>
    internal long ExpeditionStashSlotAssetId { get; }

    /// <summary>The Expedition stash container after <paramref name="departed"/> departures; zero before the first.</summary>
    internal long ExpeditionContainer(int departed) => departed <= 0 || _expeditionContainers.Length == 0 ? 0
        : _expeditionContainers[Math.Min(departed, _expeditionContainers.Length) - 1];

    /// <summary>Whether the Expeditions are open to the player: with the level for them, and for good once they departed.</summary>
    internal bool OpensExpeditions(PlayerInventory inventory) =>
        inventory.Experience >= Levels.ExperienceAt(Expeditions.Level) || inventory.Expeditions is { Departed: > 0 };

    /// <summary>The skill points a player has earned, spent or not: those of their experience and those of their departures.</summary>
    internal int SkillPointsEarned(PlayerInventory inventory) =>
        Skills.Tree.PointsEarned(Levels.PlayerLevel(inventory.Experience).Level, inventory.Experience) + (inventory.Expeditions?.SkillPoints ?? 0);

    private HashSet<long> BlueprintsOf(AresContent content)
    {
        IEnumerable<long> others = AllQuests.Select(quest => quest.Description)
            .SelectMany(quest => new[] { quest.AcceptRewardPackage, quest.CompleteRewardPackage, quest.OptionalsCompleteRewardPackage })
            .Concat(Projects.All.SelectMany(project => project.Rewards)).SelectMany(package => package?.RewardedItems ?? []).Select(reward => reward.GameAssetId)
            .Concat(Outpost.Levels.SelectMany(level => level.Rewards)).Concat(Researches.Select(research => research.Item))
            .Concat(Trials.Ranks.SelectMany(rank => rank.Rewards ?? []).SelectMany(reward => reward.All).Select(reward => reward.Item))
            .Concat(RewardPasses.Passes.SelectMany(pass => pass.Entries).SelectMany(entry => entry.Rewards).SelectMany(reward => reward.All).Select(reward => reward.Item))
            .Concat(Store.Products.SelectMany(product => product.Rewards ?? []).SelectMany(reward => reward.All).Select(reward => reward.Item));
        return [.. content.WorkshopOffers.SelectMany(offer => offer.RewardPackage.RewardedItems).Select(reward => reward.GameAssetId).Where(RecipeUnlocks.Contains).Except(others)];
    }

    // Only the offers of traders are drawn from at random, and each purchase costs something, which limits how many draws there are at once.
    private void CheckRandomRewards(OfferDescription offer, string file)
    {
        if (offer.RewardPackage.RandomRewards?.Pools is not [_, ..] pools)
        {
            return;
        }

        if (file is not (AresContent.TraderOffersFile or AresContent.EnvoyOffersFile) || offer.Cost is not ItemAmountsOfferCost { ItemAmounts: [_, ..] } cost || cost.ItemAmounts.Any(price => price.Amount <= 0)
            || pools.Any(pool => pool.Amount is < 1 or > MostDraws || pool.Items.Count == 0
                || pool.Items.Any(item => !Holds(item.GameAssetId) || item.Amount < 1 || item.Durability is not (> 0 and <= OwnedItem.FullDurability) || !(item.Weight > 0 && double.IsFinite(item.Weight)))))
        {
            throw new AresContentException($"Offer {offer.OfferId} ({offer.Title}) of {file} has random rewards: it must be a trader's with an item cost, and its pools need an amount"
                + $" of 1 to {MostDraws} and items players can hold, each with an amount, a durability and a weight above 0.");
        }
    }

    private void CheckExpeditions()
    {
        if (Expeditions.Level > Levels.LastPlayerLevel)
        {
            throw new AresContentException($"{AresContent.ExpeditionsFile} opens the Expeditions at level {Expeditions.Level}, and the last one is {Levels.LastPlayerLevel}.");
        }

        if (Expeditions.Takes.Currencies.Cast<long?>().FirstOrDefault(currency => !IsCurrency(currency!.Value)) is { } foreign)
        {
            throw new AresContentException($"{AresContent.ExpeditionsFile} takes {foreign} as a currency, which is none.");
        }
    }
}
