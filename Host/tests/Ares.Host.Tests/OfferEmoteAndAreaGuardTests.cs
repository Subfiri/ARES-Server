using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Deterministic synthetic unit tests for <see cref="OfferStock"/>, <see cref="EmoteDescriptions"/>,
/// and <see cref="InventoryAreas"/> null, corruption, and overflow guards.
/// </summary>
public sealed class OfferEmoteAndAreaGuardTests
{
    [Fact]
    public void OfferStock_saturates_period_end_on_overflow_and_handles_null_limit()
    {
        OfferDescription overflowing = Offer(id: 1, maxAmount: 2, refreshInterval: long.MaxValue);
        PlayerOfferTransaction tx = new(1, 1000, 1);

        Assert.Equal(long.MaxValue, OfferStock.Restocks(tx, overflowing));
        Assert.True(OfferStock.Lasts(tx, overflowing, long.MaxValue - 1));

        OfferDescription unlimited = Offer(id: 2, limit: null);
        Assert.False(OfferStock.Lasts(tx, unlimited, 1000));
        Assert.Equal(0, OfferStock.Bought(tx, unlimited, 1000));
        Assert.Null(OfferStock.Restocks(tx, unlimited));
    }

    [Fact]
    public void OfferStock_clamps_negative_transaction_amount_and_rejects_nulls()
    {
        OfferDescription offer = Offer(id: 3, maxAmount: 2, refreshInterval: 3600);
        PlayerOfferTransaction corrupted = new(3, 0, -5);

        Assert.Equal(0, OfferStock.Bought(corrupted, offer, 100));
        Assert.NotNull(OfferStock.Buy([corrupted], offer, times: 2, now: 100));
        Assert.Null(OfferStock.Buy([corrupted], offer, times: 3, now: 100));

        Assert.Throws<ArgumentNullException>(() => OfferStock.Buy(null!, offer, 1, 0));
        Assert.Throws<ArgumentNullException>(() => OfferStock.Buy([], null!, 1, 0));
        Assert.Throws<ArgumentNullException>(() => OfferStock.Restocks(null!, offer));
        Assert.Throws<ArgumentNullException>(() => OfferStock.Restocks(corrupted, null!));
        Assert.Throws<ArgumentNullException>(() => OfferStock.Bought(corrupted, null!, 0));
        Assert.Throws<ArgumentNullException>(() => OfferStock.Lasts(corrupted, null!, 0));
    }

    [Fact]
    public void EmoteDescriptions_rejects_null_catalog()
    {
        Assert.Throws<ArgumentNullException>(() => EmoteDescriptions.Of(null!));
    }

    [Fact]
    public void InventoryAreas_rejects_null_inventory_and_items()
    {
        Assert.Throws<ArgumentNullException>(() => InventoryAreas.Items(null!, InventoryArea.Stash));
        Assert.Throws<ArgumentNullException>(() => InventoryAreas.WithItems(null!, InventoryArea.Stash, []));
    }

    private static OfferDescription Offer(long id, long maxAmount, long refreshInterval) =>
        Offer(id, new OfferLimit(refreshInterval, maxAmount));

    private static OfferDescription Offer(long id, OfferLimit? limit) =>
        new(
            OfferId: id,
            OfferType: "shop",
            Title: "Test Offer",
            LocalizedDescription: "Test Description",
            OwnerGameAssetId: 0,
            DurationInSeconds: 0,
            IsVisible: true,
            RequiredItems: [],
            CostPackage: new OfferCostPackage([]),
            Cost: new ItemAmountsOfferCost([]),
            RewardPackage: new OfferRewardPackage([]),
            OrderIndex: 0,
            StartDate: OfferDescription.NoDate,
            EndDate: OfferDescription.NoDate,
            Limited: limit!);
}
