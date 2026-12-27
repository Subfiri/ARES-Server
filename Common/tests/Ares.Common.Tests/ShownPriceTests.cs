using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

public sealed class ShownPriceTests
{
    [Fact]
    public void Matches_accepts_same_totals_across_order_and_split_entries()
    {
        OfferCostPackage shown = new([
            new OfferCostItem(200, 3, 1.0),
            new OfferCostItem(100, 2, 1.0),
            new OfferCostItem(100, 5, 1.0),
        ]);
        ItemAmountsOfferCost charged = new([
            new ItemAssetAmount(100, 7),
            new ItemAssetAmount(200, 1),
            new ItemAssetAmount(200, 2),
        ]);

        Assert.True(ShownPrice.Matches(shown, charged));
    }

    [Fact]
    public void Matches_rejects_different_amounts_or_items()
    {
        OfferCostPackage shown = new([new OfferCostItem(100, 5, 1.0)]);

        Assert.False(ShownPrice.Matches(shown, new ItemAmountsOfferCost([new ItemAssetAmount(100, 4)])));
        Assert.False(ShownPrice.Matches(shown, new ItemAmountsOfferCost([new ItemAssetAmount(200, 5)])));
        Assert.False(ShownPrice.Matches(shown, new ItemAmountsOfferCost([])));
    }

    [Fact]
    public void Matches_accepts_empty_shown_and_empty_charged()
    {
        Assert.True(ShownPrice.Matches(new OfferCostPackage([]), new ItemAmountsOfferCost([])));
    }

    [Fact]
    public void Matches_requires_empty_shown_price_for_scrap_value_cost()
    {
        ItemScrapValueOfferCost scrap = new([100], [], 500);

        Assert.True(ShownPrice.Matches(new OfferCostPackage([]), scrap));
        Assert.False(ShownPrice.Matches(new OfferCostPackage([new OfferCostItem(100, 1, 1.0)]), scrap));
    }
}
