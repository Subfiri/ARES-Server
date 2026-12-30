using System.Collections.ObjectModel;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The coin price of each stash upgrade and the scrap value of each Bonus stash upgrade, in tier order. The tier chains
/// come from the stash content (<see cref="StashContent.Tiers"/>, <see cref="StashContent.BonusTiers"/>); the operator can
/// change the prices.
/// </summary>
public sealed class StashUpgradePrices
{
    /// <summary>
    /// Uses <paramref name="coins"/>[i] as the price of upgrading from tier i + 1 to tier i + 2 of <paramref name="stash"/>,
    /// and <paramref name="bonusValues"/>[i] as the scrap value of upgrading from Bonus tier i + 1 to Bonus tier i + 2; null
    /// keeps the Bonus stash content's own values.
    /// </summary>
    /// <exception cref="ArgumentException">Not one non-negative price per upgrade, or not one positive value per Bonus upgrade.</exception>
    public StashUpgradePrices(StashContent stash, IReadOnlyList<long> coins, IReadOnlyList<long>? bonusValues = null)
    {
        ArgumentNullException.ThrowIfNull(stash);
        ArgumentNullException.ThrowIfNull(coins);
        if (stash.Tiers.Count == 0)
        {
            throw new ArgumentException("Stash content needs at least one tier", nameof(stash));
        }

        if (stash.BonusTiers.Count == 0)
        {
            throw new ArgumentException("Stash content needs at least one Bonus tier", nameof(stash));
        }

        if (coins.Count != stash.Tiers.Count - 1 || coins.Any(price => price < 0))
        {
            throw new ArgumentException($"Stash upgrades need {stash.Tiers.Count - 1} coin prices of zero or more", nameof(coins));
        }

        bonusValues ??= [.. stash.BonusTiers.SkipLast(1).Select(tier => tier.Upgrade?.Cost is ItemScrapValueOfferCost scrap
            ? scrap.Value
            : throw new ArgumentException($"Bonus stash tier {tier.GameAssetId} needs a scrap-value upgrade cost", nameof(stash)))];
        if (bonusValues.Count != stash.BonusTiers.Count - 1 || bonusValues.Any(value => value <= 0))
        {
            throw new ArgumentException($"Bonus stash upgrades need {stash.BonusTiers.Count - 1} positive scrap values", nameof(bonusValues));
        }

        Tiers = new ReadOnlyCollection<long>([.. stash.Tiers.Select(tier => tier.GameAssetId)]);
        Coins = new ReadOnlyCollection<long>([.. coins]);
        BonusTiers = new ReadOnlyCollection<long>([.. stash.BonusTiers.Select(tier => tier.GameAssetId)]);
        BonusValues = new ReadOnlyCollection<long>([.. bonusValues]);
    }

    /// <summary>Price of each upgrade, from the first tier on.</summary>
    public IReadOnlyList<long> Coins { get; }

    /// <summary>Scrap value of each Bonus stash upgrade, from the first Bonus tier on.</summary>
    public IReadOnlyList<long> BonusValues { get; }

    /// <summary>Asset ids of the stash tiers the prices are for, from the first.</summary>
    internal IReadOnlyList<long> Tiers { get; }

    /// <summary>Asset ids of the Bonus stash tiers the values are for, from the first.</summary>
    internal IReadOnlyList<long> BonusTiers { get; }

    /// <summary>The prices the stash content's own upgrades name.</summary>
    /// <param name="stash">The stash content.</param>
    public static StashUpgradePrices Of(StashContent stash)
    {
        ArgumentNullException.ThrowIfNull(stash);
        return new StashUpgradePrices(stash, [.. stash.Tiers.SkipLast(1).Select(tier => tier.Upgrade?.Cost is ItemAmountsOfferCost { ItemAmounts.Count: > 0 } cost
            ? cost.ItemAmounts[0].Amount
            : throw new ArgumentException($"Stash tier {tier.GameAssetId} needs an item-amount upgrade cost", nameof(stash)))]);
    }
}
