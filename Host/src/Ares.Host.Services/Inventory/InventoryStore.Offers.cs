using System.Globalization;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    /// <summary>
    /// <c>GET /v1/pioneer/timed-offers/transactions</c>: the player's transaction of every limited offer bought, as last
    /// saved; the client restocks an offer with a refresh interval itself once its period is over. The transaction of an
    /// offer that never restocks is listed only while it counts at <paramref name="now"/>: during the window it was bought in.
    /// Scrappy's finds and food are transactions too.
    /// </summary>
    public TimedOfferTransactionsResponse TimedOfferTransactions(DateTimeOffset now)
    {
        long seconds = now.ToUnixTimeSeconds();
        lock (_lock)
        {
            Refresh();
            return new TimedOfferTransactionsResponse(
            [
                .. Transactions(_state with
                {
                    OfferTransactions = [.. _state.OfferTransactions.Where(transaction => Catalog.Offer(transaction.OfferId) is { } known
                        && (known.Limited.RefreshInterval > 0
                            || Catalog.OfferOnSale(transaction.OfferId, seconds) is { } offer && OfferStock.Lasts(transaction, offer, seconds)))],
                }),
            ]);
        }
    }

    /// <summary>
    /// The limited offers on sale at <paramref name="now"/> the player bought in their current period, with the purchases
    /// and when the offer restocks; offers not listed have their full stock.
    /// </summary>
    public IReadOnlyList<OfferPurchases> BoughtOffers(DateTimeOffset now)
    {
        long seconds = now.ToUnixTimeSeconds();
        lock (_lock)
        {
            Refresh();
            return
            [
                .. _state.OfferTransactions.Select(transaction => (Transaction: transaction, Offer: Catalog.OfferOnSale(transaction.OfferId, seconds)))
                    .Where(pair => pair.Offer is not null)
                    .Select(pair => new OfferPurchases(pair.Offer!, OfferStock.Bought(pair.Transaction, pair.Offer!, seconds),
                        OfferStock.Restocks(pair.Transaction, pair.Offer!) is { } restocks ? DateTimeOffset.FromUnixTimeSeconds(restocks) : null))
                    .Where(purchases => purchases.Bought > 0),
            ];
        }
    }

    /// <summary>
    /// Gives the player the full stock of limited offer <paramref name="offerId"/>, or of every limited offer when null, by
    /// forgetting its purchases. A client shows the restocked offers from its next sign-in.
    /// </summary>
    /// <returns>How many offers had purchases to forget.</returns>
    public int RestockOffers(long? offerId = null)
    {
        lock (_lock)
        {
            Refresh();
            PlayerOfferTransaction[] kept = [.. _state.OfferTransactions.Where(transaction => offerId is { } only && transaction.OfferId != only)];
            int forgotten = _state.OfferTransactions.Count - kept.Length;
            if (forgotten > 0)
            {
                Save(_state with { OfferTransactions = kept });
            }

            return forgotten;
        }
    }

    // Every transaction of a saved inventory whose offer still exists in the catalog.
    private IEnumerable<OfferTransaction> Transactions(PlayerInventory inventory) =>
        inventory.OfferTransactions.Select(Transaction).OfType<OfferTransaction>().Concat(inventory.Scrappy is { } scrappy ? Transactions(scrappy) : []);

    // The transactions a batch created and updated, from the inventory before and after it. A batch never removes one.
    private OfferChanges ChangedTransactions(PlayerInventory before, PlayerInventory after)
    {
        Dictionary<string, OfferTransaction> known = Transactions(before).ToDictionary(transaction => transaction.TransactionId, StringComparer.Ordinal);
        ILookup<bool, OfferTransaction> changed = Transactions(after).Where(transaction => known.GetValueOrDefault(transaction.TransactionId) != transaction)
            .ToLookup(transaction => known.ContainsKey(transaction.TransactionId));
        return new OfferChanges([.. changed[false].Select(Changed)], [.. changed[true].Select(Changed)], []);
    }

    // The current transactions of the offers a batch buys, which a retried batch reasserts.
    private IReadOnlyList<ChangedOfferTransaction> OfferTransactionsOf(PlayerInventory current, IReadOnlyList<InventoryOperation> operations) =>
        [.. Transactions(current).Where(transaction => operations.OfType<AcceptOffer>().Any(purchase => purchase.OfferId == transaction.OfferId)).Select(Changed)];

    private static ChangedOfferTransaction Changed(OfferTransaction transaction) =>
        new(transaction.TransactionId, transaction.OfferId, transaction.Amount, transaction.StartTime);

    // The wire transaction. Its id derives from the player and the offer, and its owner id from the player and the offer's
    // owner, so every offer of one trader shares it.
    private OfferTransaction? Transaction(PlayerOfferTransaction transaction)
    {
        if (Catalog.Offer(transaction.OfferId) is not { } offer)
        {
            return null;
        }

        return new OfferTransaction(transaction.Amount, offer.DurationInSeconds, offer.OfferId,
            InventoryProjection.StructuralId(_userId, "offer-owners/" + offer.OwnerGameAssetId.ToString(CultureInfo.InvariantCulture)), transaction.StartTime,
            InventoryProjection.StructuralId(_userId, "offer-transactions/" + offer.OfferId.ToString(CultureInfo.InvariantCulture)));
    }
}
