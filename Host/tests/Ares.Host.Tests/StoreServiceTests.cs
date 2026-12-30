using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class StoreServiceTests
{
    private const long RaiderTokens = 941631263;
    private const long RewardItem = 555;
    private const long T0 = 1_700_000_000;

    private static OfferDescription TokenOffer(
        long price = 100,
        bool isVisible = true,
        long startDate = OfferDescription.NoDate,
        long endDate = OfferDescription.NoDate,
        long maxAmount = 2,
        long refreshInterval = 86_400) => new(
        OfferId: 901,
        OfferType: "STORE",
        Title: "Starter Pack",
        LocalizedDescription: "",
        OwnerGameAssetId: 0,
        DurationInSeconds: 0,
        IsVisible: isVisible,
        RequiredItems: [],
        CostPackage: new OfferCostPackage([new OfferCostItem(RaiderTokens, price, 1.0)]),
        Cost: new ItemAmountsOfferCost([new ItemAssetAmount(RaiderTokens, price)]),
        RewardPackage: new OfferRewardPackage([new OfferRewardedItem(RewardItem, 3, 1.0, [], "", 0, false)]),
        OrderIndex: 0,
        StartDate: startDate,
        EndDate: endDate,
        Limited: new OfferLimit(refreshInterval, maxAmount));

    [Fact]
    public void Purchase_deducts_raider_tokens_enforces_stock_and_window_and_grants_items()
    {
        OfferDescription offer = TokenOffer(price: 150, startDate: T0, endDate: T0 + 1000, maxAmount: 2);

        StorePurchaseResult beforeStart = StoreService.TryPurchaseWithRaiderTokens(offer, [], RaiderTokens, 500, 1, T0 - 1);
        Assert.False(beforeStart.Succeeded);
        Assert.Equal("offer_unavailable", beforeStart.Error);

        StorePurchaseResult bought = StoreService.TryPurchaseWithRaiderTokens(offer, [], RaiderTokens, 500, 2, T0 + 10);
        Assert.True(bought.Succeeded);
        Assert.Equal(200, bought.RemainingRaiderTokens);
        Assert.Equal([new ItemAssetAmount(RewardItem, 6)], bought.GrantedItems);

        StorePurchaseResult overStock = StoreService.TryPurchaseWithRaiderTokens(
            offer, bought.UpdatedTransactions, RaiderTokens, 200, 1, T0 + 20);
        Assert.False(overStock.Succeeded);
        Assert.Equal("stock_limit_reached", overStock.Error);

        StorePurchaseResult tooPoor = StoreService.TryPurchaseWithRaiderTokens(offer, [], RaiderTokens, 50, 1, T0 + 10);
        Assert.False(tooPoor.Succeeded);
        Assert.Equal("insufficient_raider_tokens", tooPoor.Error);
    }

    [Fact]
    public void ReconcileProducts_is_idempotent_and_skips_unknown_products()
    {
        Dictionary<string, IReadOnlyList<ItemAssetAmount>> catalog = new(StringComparer.Ordinal)
        {
            ["bundle_a"] = [new ItemAssetAmount(RaiderTokens, 500)],
            ["bundle_b"] = [new ItemAssetAmount(RaiderTokens, 250), new ItemAssetAmount(RewardItem, 1)],
        };
        HashSet<string> alreadyGranted = new(StringComparer.Ordinal) { "bundle_a" };

        StoreReconcileResult result = StoreService.ReconcileProducts(
            ["bundle_a", "bundle_b", "bundle_b", "unknown_sku", " "],
            alreadyGranted,
            catalog);

        Assert.Equal(["bundle_b"], result.ReconciledProductIds);
        Assert.Equal(["bundle_b"], result.Response.ProductIds);
        Assert.Equal([new ItemAssetAmount(RewardItem, 1), new ItemAssetAmount(RaiderTokens, 250)], result.GrantedItems);
    }
}
