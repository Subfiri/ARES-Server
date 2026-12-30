using System.Diagnostics.CodeAnalysis;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The stock of limited offers (<see cref="OfferDescription.Limited"/>): <see cref="OfferLimit.MaxAmount"/> purchases per
/// period of <see cref="OfferLimit.RefreshInterval"/> seconds. Periods follow each other from the Unix epoch, so a daily
/// offer restocks at 00:00 UTC. An offer with a refresh interval of zero never restocks: its one period is the time it is
/// sold, from its <see cref="OfferDescription.StartDate"/> on (from the epoch when it has none), so an offer sold again
/// in a later window has its full stock again. A player's one transaction per limited offer holds the purchases of the
/// period it started in; the stock left derives from it.
/// </summary>
internal static class OfferStock
{
    /// <summary>Unix seconds at which the period of <paramref name="offer"/> holding <paramref name="now"/> started.</summary>
    private static long PeriodStart(OfferDescription offer, long now)
    {
        long interval = offer.Limited!.RefreshInterval;
        if (interval <= 0)
        {
            return Math.Max(offer.StartDate, 0);
        }

        long elapsed = now % interval;
        return now - (elapsed < 0 ? elapsed + interval : elapsed);
    }

    private static long PeriodEnd(long startTime, long refreshInterval) =>
        startTime >= 0 && refreshInterval > long.MaxValue - startTime ? long.MaxValue : startTime + refreshInterval;

    /// <summary>
    /// Purchases of the period holding <paramref name="now"/>: those of <paramref name="transaction"/> while its period
    /// lasts, else none.
    /// </summary>
    internal static long Bought(PlayerOfferTransaction? transaction, OfferDescription offer, long now)
    {
        ArgumentNullException.ThrowIfNull(offer);
        return Lasts(transaction, offer, now) ? Math.Max(0, transaction.Amount) : 0;
    }

    /// <summary>
    /// Unix seconds at which the period of <paramref name="transaction"/> ends and <paramref name="offer"/> has its full
    /// stock again: the end of a refresh interval, or of the time the offer is sold; null when it is sold for good.
    /// </summary>
    internal static long? Restocks(PlayerOfferTransaction transaction, OfferDescription offer)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(offer);
        return offer.Limited is { RefreshInterval: > 0 } limit ? PeriodEnd(transaction.StartTime, limit.RefreshInterval)
            : offer.EndDate != OfferDescription.NoDate ? offer.EndDate
            : null;
    }

    /// <summary>
    /// The transactions after buying <paramref name="offer"/> <paramref name="times"/> times at <paramref name="now"/>:
    /// unchanged for an unlimited offer; else the offer's transaction counts them in the current period, starting it anew
    /// when its period is over. Returns null when the purchases exceed the stock left.
    /// </summary>
    internal static IReadOnlyList<PlayerOfferTransaction>? Buy(IReadOnlyList<PlayerOfferTransaction> transactions, OfferDescription offer, long times, long now)
    {
        ArgumentNullException.ThrowIfNull(transactions);
        ArgumentNullException.ThrowIfNull(offer);
        if (times <= 0)
        {
            return null;
        }

        if (offer.Limited is not { MaxAmount: > 0 } limit)
        {
            return transactions;
        }

        PlayerOfferTransaction? current = transactions.FirstOrDefault(transaction => transaction.OfferId == offer.OfferId);
        long bought = Bought(current, offer, now);
        if (bought >= limit.MaxAmount || times > limit.MaxAmount - bought)
        {
            return null;
        }

        PlayerOfferTransaction next = Lasts(current, offer, now) ? current with { Amount = bought + times }
            : new PlayerOfferTransaction(offer.OfferId, PeriodStart(offer, now), times);
        return current is null ? [.. transactions, next]
            : [.. transactions.Select(transaction => transaction.OfferId == offer.OfferId ? next : transaction)];
    }

    /// <summary>Whether the period of <paramref name="transaction"/> still holds <paramref name="now"/>.</summary>
    internal static bool Lasts([NotNullWhen(true)] PlayerOfferTransaction? transaction, OfferDescription offer, long now)
    {
        ArgumentNullException.ThrowIfNull(offer);
        return transaction is not null && offer.Limited is { } limit
            && (limit.RefreshInterval > 0 ? now < PeriodEnd(transaction.StartTime, limit.RefreshInterval)
                : transaction.StartTime == PeriodStart(offer, now));
    }
}

/// <summary>A player's purchases of a limited offer in its current period.</summary>
/// <param name="Offer">The offer.</param>
/// <param name="Bought">Purchases in the current period; the stock left is <see cref="OfferLimit.MaxAmount"/> minus them.</param>
/// <param name="Restocks">When the period ends and the offer has its full stock again; null when it never restocks.</param>
public sealed record OfferPurchases(OfferDescription Offer, long Bought, DateTimeOffset? Restocks);
