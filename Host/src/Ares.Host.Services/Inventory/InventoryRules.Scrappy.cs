using Ares.Common.Game.Content;
using Ares.Common.Game.Expeditions;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>
    /// Scrappy after a raid the player was in for <paramref name="seconds"/>: he brings the find of his level for it, and eats
    /// the oldest waiting food that such a raid is long enough for. Nothing changes while he is full.
    /// </summary>
    internal PlayerScrappy AfterRaid(PlayerScrappy scrappy, double seconds, bool extracted, long now)
    {
        ScrappyContent content = catalog.Scrappy;
        if (!double.IsFinite(seconds) || seconds < 0
            || scrappy.Finds.Sum(find => find.Rounds) >= content.StoredRounds
            || content.Find(scrappy.Level, seconds, extracted) is not { } found)
        {
            return scrappy;
        }

        ScrappyFood? eaten = scrappy.Food.FirstOrDefault(food => !food.Eaten && seconds >= content.Offer(food.OfferId).DurationInSeconds);
        return scrappy with
        {
            Finds = scrappy.Finds.Any(find => find.OfferId == found) ? [.. scrappy.Finds.Select(find => find.OfferId == found ? find with { Rounds = find.Rounds + 1 } : find)]
                : [.. scrappy.Finds, new ScrappyFind(found, 1, now)],
            Food = [.. scrappy.Food.Select(food => food == eaten ? food with { Eaten = true } : food)],
        };
    }

    /// <summary>
    /// Moves everything Scrappy gathered, and what the food he ate brought, to the stash, with the extra item of each piece and what the player's
    /// Expeditions add. Food still waiting stays. Returns null when the stash has no room for all of it.
    /// </summary>
    internal PlayerInventory? Collect(PlayerInventory inventory, PlayerScrappy scrappy, string etag, long updatedAt)
    {
        ScrappyContent content = catalog.Scrappy;
        ILookup<bool, ScrappyFood> food = scrappy.Food.ToLookup(piece => piece.Eaten);
        IEnumerable<(OfferRewardPackage Package, long Times)> gathered =
        [
            .. scrappy.Finds.Select(find => (content.Offer(find.OfferId).RewardPackage, (long)find.Rounds)),
            .. food[true].Select(piece => (content.Offer(piece.OfferId).RewardPackage, 1L)),
            .. food[true].Select(piece => content.Extra(piece.OfferId, piece.Id)).OfType<ItemAssetAmount>().Select(extra => (Reward(extra), 1L)),
            .. More(scrappy.Finds, catalog.ExpeditionBook.Buff(inventory.Expeditions, updatedAt / 1000)).Select(more => (Reward(more), 1L)),
        ];
        PlayerInventory? collected = inventory with { Scrappy = scrappy with { Finds = [], Food = [.. food[false]] } };
        foreach ((OfferRewardPackage package, long times) in gathered)
        {
            collected = Give(collected, package, times, etag, updatedAt);
            if (collected is null)
            {
                return null;
            }
        }

        return collected;

        // What a buff adds to what he found in all the raids, per item and with halves rounded up.
        IEnumerable<ItemAssetAmount> More(IReadOnlyList<ScrappyFind> finds, ExpeditionBuff? buff) => buff is null ? [] : finds
            .SelectMany(find => content.Offer(find.OfferId).RewardPackage.RewardedItems.Select(item => new ItemAssetAmount(item.GameAssetId, item.Amount * find.Rounds)))
            .GroupBy(item => item.GameAssetId)
            .Select(items => new ItemAssetAmount(items.Key, (long)Math.Floor(items.Sum(item => item.Amount) * ExpeditionBook.More(buff.Scrappy) + 0.5)))
            .Where(item => item.Amount > 0);

        static OfferRewardPackage Reward(ItemAssetAmount item) =>
            new([new OfferRewardedItem(item.GameAssetId, item.Amount, OwnedItem.FullDurability, [], "", MaxAmount: 0, HideInUi: false)]);
    }

    // Queues food already paid for. Returns null with the reason when too much would wait.
    private PlayerInventory? Feed(PlayerInventory inventory, long offerId, long times, long now, out string rejection)
    {
        rejection = "scrappy_not_hungry";
        return times > 0 && inventory.Scrappy is { } scrappy && times <= catalog.Scrappy.FoodQueue - scrappy.Food.Count(food => !food.Eaten)
            ? inventory with
            {
                Scrappy = scrappy with { Food = [.. scrappy.Food, .. Enumerable.Range(0, (int)times).Select(_ => new ScrappyFood(Guid.NewGuid().ToString("D"), offerId, now, Eaten: false))] },
            } : null;
    }
}
