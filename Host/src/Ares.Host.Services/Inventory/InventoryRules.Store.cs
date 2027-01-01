using Ares.Common.Game.Store;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>
    /// Buys products of the store, all or none. A bundle costs less by the price of what the player owns of it, as the client shows it.
    /// Returns null with the reason when one is not sold or owned already, gives the premium of a Reward Pass that is not open, the client
    /// showed another price, the player has too little to pay, or the stash has no room.
    /// </summary>
    internal PlayerInventory? BuyProducts(PlayerInventory inventory, PurchaseProductsRequest request, string etag, long updatedAt, long now, out string rejection)
    {
        rejection = "product_not_sold";
        if (request.ProductIds is not [_, ..] products)
        {
            return null;
        }

        Dictionary<long, long> total = [];
        foreach (long id in products)
        {
            rejection = "product_not_sold";
            if (catalog.Store.OnSale(id, now) is not { } product || catalog.Store.Gives(product).Any(item => catalog.RewardPassBook.IsClosedPremium(item.Item, now)))
            {
                return null;
            }

            rejection = "product_already_owned";
            if (OwnsProduct(inventory, product))
            {
                return null;
            }

            long cost = Math.Max(0, product.Cost - catalog.Store.Parts(product).Where(part => OwnsProduct(inventory, part)).Sum(part => part.Cost));
            long currency = catalog.StoreBook.Currency(product);
            total[currency] = total.GetValueOrDefault(currency) + cost;
            rejection = "insufficient_funds";
            if (Pay(inventory, [new ItemAssetAmount(currency, cost)], 1, null, [], etag, updatedAt) is not { } paid)
            {
                return null;
            }

            rejection = "stash_full";
            if (GiveQuestReward(paid, RewardPackages.Of(catalog.Store.Gives(product)), etag, updatedAt) is not { } given)
            {
                return null;
            }

            inventory = given;
        }

        rejection = "product_price_changed";
        return request.PurchaseCheck?.CostItems?.Any(shown => total.TryGetValue(shown.GameAssetId, out long cost) && shown.Amount != cost) == true ? null

            // A Reward Pass gives at once what the player has reached of it.
            : ClaimRewardPass(inventory, etag, updatedAt, now);
    }

    // Whether the player has all a product gives of what is owned once: looks, emotes and unlocks, and of a bundle every product. What goes to
    // the stash can be bought again.
    private bool OwnsProduct(PlayerInventory inventory, StoreProduct product)
    {
        if (product.Bundle is [_, ..])
        {
            return catalog.Store.Parts(product).All(part => OwnsProduct(inventory, part));
        }

        long[] once = [.. catalog.Store.Gives(product).SelectMany(item => item.All).Select(item => item.Item).Where(asset => catalog.IsUnlock(asset) || catalog.CosmeticReward(asset) is not null)];
        IReadOnlyList<long> looks = (inventory.Cosmetics ?? catalog.CosmeticRules.Initial).Owned;
        return once.Length > 0 && once.All(asset => inventory.Unlocks.Contains(asset) || looks.Contains(asset));
    }
}
