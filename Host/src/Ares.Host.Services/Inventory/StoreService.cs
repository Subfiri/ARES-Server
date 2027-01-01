using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>Outcome of attempting a store purchase with Raider Tokens.</summary>
public sealed record StorePurchaseResult(
    bool Succeeded,
    string? Error,
    IReadOnlyList<PlayerOfferTransaction> UpdatedTransactions,
    long RemainingRaiderTokens,
    IReadOnlyList<ItemAssetAmount> GrantedItems)
{
    public static StorePurchaseResult Failed(
        string error,
        IReadOnlyList<PlayerOfferTransaction> transactions,
        long remainingRaiderTokens) =>
        new(false, error, transactions, remainingRaiderTokens, []);
}

/// <summary>Outcome of reconciling external store product entitlements.</summary>
public sealed record StoreReconcileResult(
    StoreReconcileResponse Response,
    IReadOnlyList<string> ReconciledProductIds,
    IReadOnlyList<ItemAssetAmount> GrantedItems);

/// <summary>
/// Server-side store purchase validation (reusing <see cref="OfferDescription"/> and <see cref="OfferStock"/>)
/// and idempotent store entitlement reconciliation compatible with <see cref="StoreReconcileResponse"/>.
/// </summary>
public static class StoreService
{
    /// <summary>Checks whether <paramref name="offer"/> is visible and within its active date window.</summary>
    public static bool IsAvailable(OfferDescription offer, long nowUnixSeconds)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (!offer.IsVisible)
        {
            return false;
        }

        if (offer.StartDate != OfferDescription.NoDate && nowUnixSeconds < offer.StartDate)
        {
            return false;
        }

        return offer.EndDate == OfferDescription.NoDate || nowUnixSeconds < offer.EndDate;
    }

    /// <summary>
    /// Validates and applies a store purchase paid in Raider Tokens, enforcing offer window,
    /// balance, and <see cref="OfferStock"/> purchase limits.
    /// </summary>
    public static StorePurchaseResult TryPurchaseWithRaiderTokens(
        OfferDescription offer,
        IReadOnlyList<PlayerOfferTransaction> existingTransactions,
        long raiderTokenAssetId,
        long currentRaiderTokens,
        int quantity,
        long nowUnixSeconds)
    {
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentNullException.ThrowIfNull(existingTransactions);
        if (quantity <= 0)
        {
            return StorePurchaseResult.Failed("invalid_quantity", existingTransactions, currentRaiderTokens);
        }

        if (currentRaiderTokens < 0)
        {
            return StorePurchaseResult.Failed("insufficient_raider_tokens", existingTransactions, currentRaiderTokens);
        }

        if (!IsAvailable(offer, nowUnixSeconds))
        {
            return StorePurchaseResult.Failed("offer_unavailable", existingTransactions, currentRaiderTokens);
        }

        if (offer.Cost is not ItemAmountsOfferCost itemCost)
        {
            return StorePurchaseResult.Failed("unsupported_cost_type", existingTransactions, currentRaiderTokens);
        }

        if (itemCost.ItemAmounts.Any(item => item.GameAssetId != raiderTokenAssetId))
        {
            return StorePurchaseResult.Failed("unsupported_currency", existingTransactions, currentRaiderTokens);
        }

        if (itemCost.ItemAmounts.Any(item => item.Amount < 0))
        {
            return StorePurchaseResult.Failed("invalid_cost", existingTransactions, currentRaiderTokens);
        }

        long unitCost = 0;
        foreach (ItemAssetAmount item in itemCost.ItemAmounts)
        {
            if (item.Amount > long.MaxValue - unitCost)
            {
                return StorePurchaseResult.Failed("insufficient_raider_tokens", existingTransactions, currentRaiderTokens);
            }

            unitCost += item.Amount;
        }

        if (unitCost > 0 && quantity > currentRaiderTokens / unitCost)
        {
            return StorePurchaseResult.Failed("insufficient_raider_tokens", existingTransactions, currentRaiderTokens);
        }

        long totalCost = unitCost * quantity;

        IReadOnlyList<PlayerOfferTransaction>? updatedTransactions = OfferStock.Buy(existingTransactions, offer, quantity, nowUnixSeconds);
        if (updatedTransactions is null)
        {
            return StorePurchaseResult.Failed("stock_limit_reached", existingTransactions, currentRaiderTokens);
        }

        Dictionary<long, long> rewards = [];
        foreach (OfferRewardedItem entry in offer.RewardPackage.RewardedItems)
        {
            if (entry.Amount <= 0)
            {
                continue;
            }

            long add = entry.Amount > long.MaxValue / quantity ? long.MaxValue : entry.Amount * quantity;
            long current = rewards.GetValueOrDefault(entry.GameAssetId);
            rewards[entry.GameAssetId] = add > long.MaxValue - current ? long.MaxValue : current + add;
        }

        IReadOnlyList<ItemAssetAmount> granted = [.. rewards
            .OrderBy(pair => pair.Key)
            .Select(pair => new ItemAssetAmount(pair.Key, pair.Value))];

        return new StorePurchaseResult(
            Succeeded: true,
            Error: null,
            UpdatedTransactions: updatedTransactions,
            RemainingRaiderTokens: currentRaiderTokens - totalCost,
            GrantedItems: granted);
    }

    /// <summary>
    /// Idempotently reconciles pending store product IDs against already-granted entitlements
    /// and a catalog of known product reward packages.
    /// </summary>
    public static StoreReconcileResult ReconcileProducts(
        IReadOnlyList<string> pendingProductIds,
        IReadOnlySet<string> alreadyGrantedProductIds,
        IReadOnlyDictionary<string, IReadOnlyList<ItemAssetAmount>> productRewards)
    {
        ArgumentNullException.ThrowIfNull(pendingProductIds);
        ArgumentNullException.ThrowIfNull(alreadyGrantedProductIds);
        ArgumentNullException.ThrowIfNull(productRewards);
        List<string> reconciled = [];
        HashSet<string> seen = new(alreadyGrantedProductIds, StringComparer.Ordinal);
        Dictionary<long, long> totals = [];

        foreach (string productId in pendingProductIds)
        {
            if (string.IsNullOrWhiteSpace(productId) || !seen.Add(productId))
            {
                continue;
            }

            if (!productRewards.TryGetValue(productId, out IReadOnlyList<ItemAssetAmount>? rewards))
            {
                continue;
            }

            reconciled.Add(productId);
            foreach (ItemAssetAmount reward in rewards)
            {
                if (reward.Amount <= 0)
                {
                    continue;
                }

                long current = totals.GetValueOrDefault(reward.GameAssetId);
                totals[reward.GameAssetId] = reward.Amount > long.MaxValue - current ? long.MaxValue : current + reward.Amount;
            }
        }

        IReadOnlyList<ItemAssetAmount> granted = [.. totals
            .OrderBy(pair => pair.Key)
            .Select(pair => new ItemAssetAmount(pair.Key, pair.Value))];

        return new StoreReconcileResult(
            Response: new StoreReconcileResponse(Changeset.Empty, [.. reconciled.Select(id => long.TryParse(id, out long parsed) ? parsed : 0L)]),
            ReconciledProductIds: reconciled,
            GrantedItems: granted);
    }
}
