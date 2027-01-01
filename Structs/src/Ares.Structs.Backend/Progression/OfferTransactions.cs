using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>
/// A player's purchases of a limited offer (<see cref="OfferDescription.Limited"/>) in its current period. The trade
/// screen shows <see cref="OfferLimit.MaxAmount"/> minus <paramref name="Amount"/> as the stock left until
/// <paramref name="StartTime"/> plus <see cref="OfferLimit.RefreshInterval"/>, and the full stock from then on.
/// </summary>
/// <param name="Amount">Purchases since <paramref name="StartTime"/>.</param>
/// <param name="DurationInSeconds">The offer's <see cref="OfferDescription.DurationInSeconds"/>; zero for trader offers.</param>
/// <param name="OfferId">The offer bought.</param>
/// <param name="OwnerInstanceId">Instance id (a GUID) of the player's item of the offer's owner; one per owner.</param>
/// <param name="StartTime">Unix seconds at which the period of <paramref name="Amount"/> started.</param>
/// <param name="TransactionId">The transaction's id (a GUID); a player has one per limited offer.</param>
public sealed record OfferTransaction(
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("durationInSeconds")] long DurationInSeconds,
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("ownerInstanceId")] string OwnerInstanceId,
    [property: JsonPropertyName("startTime")] long StartTime,
    [property: JsonPropertyName("transactionId")] string TransactionId);

/// <summary>
/// An <see cref="OfferTransaction"/> as a <see cref="Changeset"/> carries it: under a shorter name for its id, and without the
/// members a change never touches. The game replaces the transaction it knows by this id.
/// </summary>
/// <param name="Id">The <see cref="OfferTransaction.TransactionId"/>.</param>
/// <param name="OfferId">The offer bought.</param>
/// <param name="Amount">Purchases since <paramref name="StartTime"/>.</param>
/// <param name="StartTime">Unix seconds at which the period of <paramref name="Amount"/> started.</param>
public sealed record ChangedOfferTransaction(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("startTime")] long StartTime);

/// <summary>
/// Reply of the call that collects Scrappy's finds. The member name is assumed from the other inventory calls; the client's
/// reply has a second member whose name is not decoded. After a successful call the client reads the transactions again.
/// </summary>
/// <param name="Changeset">Every change the call made.</param>
public sealed record ClaimRoundCraftingOffersResponse([property: JsonPropertyName("changeset")] Changeset Changeset);

/// <summary>Response of <c>GET /v1/pioneer/timed-offers/transactions</c>: every offer transaction of the player.</summary>
public sealed record TimedOfferTransactionsResponse(
    [property: JsonPropertyName("timedOfferTransactions")] IReadOnlyList<OfferTransaction> TimedOfferTransactions);
