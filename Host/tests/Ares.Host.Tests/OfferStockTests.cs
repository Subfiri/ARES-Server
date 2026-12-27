using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class OfferStockTests
{
    private const long DailySeconds = 86_400;

    [Fact]
    public void Unlimited_offer_returns_transactions_unchanged()
    {
        OfferDescription offer = Offer(id: 1, maxAmount: 0, refreshInterval: DailySeconds);
        IReadOnlyList<PlayerOfferTransaction> existing = [new(99, 0, 1)];

        IReadOnlyList<PlayerOfferTransaction>? result = OfferStock.Buy(existing, offer, times: 5, now: 1_000);

        Assert.Same(existing, result);
    }

    [Fact]
    public void Periodic_offer_tracks_purchases_within_period_and_resets_next_period()
    {
        OfferDescription offer = Offer(id: 10, maxAmount: 3, refreshInterval: DailySeconds);
        const long DayStart = 1_700_006_400; // aligned to 86400

        IReadOnlyList<PlayerOfferTransaction>? afterFirst = OfferStock.Buy([], offer, times: 2, now: DayStart + 100);
        Assert.NotNull(afterFirst);
        PlayerOfferTransaction tx = Assert.Single(afterFirst);
        Assert.Equal(DayStart, tx.StartTime);
        Assert.Equal(2, tx.Amount);
        Assert.Equal(2, OfferStock.Bought(tx, offer, DayStart + DailySeconds - 1));
        Assert.True(OfferStock.Lasts(tx, offer, DayStart + DailySeconds - 1));

        Assert.Equal(0, OfferStock.Bought(tx, offer, DayStart + DailySeconds));
        Assert.False(OfferStock.Lasts(tx, offer, DayStart + DailySeconds));

        IReadOnlyList<PlayerOfferTransaction>? afterReset = OfferStock.Buy(afterFirst, offer, times: 1, now: DayStart + DailySeconds + 50);
        Assert.NotNull(afterReset);
        PlayerOfferTransaction resetTx = Assert.Single(afterReset);
        Assert.Equal(DayStart + DailySeconds, resetTx.StartTime);
        Assert.Equal(1, resetTx.Amount);
    }

    [Fact]
    public void Periodic_offer_rejects_purchase_exceeding_remaining_stock()
    {
        OfferDescription offer = Offer(id: 11, maxAmount: 2, refreshInterval: DailySeconds);
        const long Now = DailySeconds * 10 + 500;

        IReadOnlyList<PlayerOfferTransaction>? afterFirst = OfferStock.Buy([], offer, times: 1, now: Now);
        Assert.NotNull(afterFirst);
        Assert.Null(OfferStock.Buy(afterFirst, offer, times: 2, now: Now + 10));
        IReadOnlyList<PlayerOfferTransaction>? afterExact = OfferStock.Buy(afterFirst, offer, times: 1, now: Now + 10);
        Assert.NotNull(afterExact);
        Assert.Equal(2, Assert.Single(afterExact).Amount);
    }

    [Fact]
    public void Non_restocking_offer_scopes_purchases_to_its_start_date_window()
    {
        const long FirstStart = 1_700_000_000;
        const long SecondStart = 1_700_500_000;
        OfferDescription firstWindow = Offer(id: 20, maxAmount: 2, refreshInterval: 0, startDate: FirstStart, endDate: FirstStart + 10_000);
        OfferDescription secondWindow = Offer(id: 20, maxAmount: 2, refreshInterval: 0, startDate: SecondStart, endDate: SecondStart + 10_000);

        IReadOnlyList<PlayerOfferTransaction>? boughtFirst = OfferStock.Buy([], firstWindow, times: 2, now: FirstStart + 50);
        Assert.NotNull(boughtFirst);
        PlayerOfferTransaction tx = Assert.Single(boughtFirst);
        Assert.Equal(FirstStart, tx.StartTime);
        Assert.Equal(2, OfferStock.Bought(tx, firstWindow, FirstStart + 9_999));
        Assert.Null(OfferStock.Buy(boughtFirst, firstWindow, times: 1, now: FirstStart + 9_999));

        // Same offer sold again in a later window has full stock again.
        Assert.False(OfferStock.Lasts(tx, secondWindow, SecondStart + 10));
        Assert.Equal(0, OfferStock.Bought(tx, secondWindow, SecondStart + 10));
        IReadOnlyList<PlayerOfferTransaction>? boughtSecond = OfferStock.Buy(boughtFirst, secondWindow, times: 1, now: SecondStart + 10);
        Assert.NotNull(boughtSecond);
        Assert.Equal(SecondStart, Assert.Single(boughtSecond).StartTime);
        Assert.Equal(1, Assert.Single(boughtSecond).Amount);
    }

    [Fact]
    public void Non_restocking_offer_clamps_missing_or_negative_start_date_to_epoch()
    {
        OfferDescription offer = Offer(id: 21, maxAmount: 1, refreshInterval: 0, startDate: OfferDescription.NoDate, endDate: OfferDescription.NoDate);

        IReadOnlyList<PlayerOfferTransaction>? bought = OfferStock.Buy([], offer, times: 1, now: 12_345);
        Assert.NotNull(bought);
        PlayerOfferTransaction tx = Assert.Single(bought);
        Assert.Equal(0, tx.StartTime);
        Assert.True(OfferStock.Lasts(tx, offer, 999_999));
        Assert.Null(OfferStock.Restocks(tx, offer));
    }

    [Fact]
    public void Restocks_returns_period_end_for_refreshing_end_date_for_windowed_and_null_for_permanent()
    {
        OfferDescription periodic = Offer(id: 30, maxAmount: 1, refreshInterval: 3600);
        Assert.Equal(7200 + 3600, OfferStock.Restocks(new PlayerOfferTransaction(30, 7200, 1), periodic));

        OfferDescription windowed = Offer(id: 31, maxAmount: 1, refreshInterval: 0, startDate: 1000, endDate: 5000);
        Assert.Equal(5000, OfferStock.Restocks(new PlayerOfferTransaction(31, 1000, 1), windowed));

        OfferDescription permanent = Offer(id: 32, maxAmount: 1, refreshInterval: 0, startDate: 1000, endDate: OfferDescription.NoDate);
        Assert.Null(OfferStock.Restocks(new PlayerOfferTransaction(32, 1000, 1), permanent));
    }

    [Fact]
    public void Buy_preserves_other_offer_transactions_and_updates_existing_in_place()
    {
        OfferDescription offer = Offer(id: 40, maxAmount: 5, refreshInterval: DailySeconds);
        IReadOnlyList<PlayerOfferTransaction> existing = [new(99, 0, 2), new(40, 0, 1)];

        IReadOnlyList<PlayerOfferTransaction>? updated = OfferStock.Buy(existing, offer, times: 2, now: 100);
        Assert.NotNull(updated);

        Assert.Equal(2, updated.Count);
        Assert.Contains(updated, tx => tx is { OfferId: 99, Amount: 2 });
        Assert.Contains(updated, tx => tx is { OfferId: 40, Amount: 3, StartTime: 0 });
    }

    private static OfferDescription Offer(
        long id,
        long maxAmount,
        long refreshInterval,
        long startDate = OfferDescription.NoDate,
        long endDate = OfferDescription.NoDate) =>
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
            StartDate: startDate,
            EndDate: endDate,
            Limited: new OfferLimit(refreshInterval, maxAmount));
}
