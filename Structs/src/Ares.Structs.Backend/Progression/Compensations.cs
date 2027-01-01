using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>Response of <c>GET /v1/pioneer/compensations</c>: the items that came with messages, also those claimed already.</summary>
public sealed record CompensationsResponse([property: JsonPropertyName("compensations")] IReadOnlyList<Compensation> Compensations);

/// <summary>Items that came with a message in the player's inbox, to claim once.</summary>
/// <param name="Id">Its id, which the message names.</param>
/// <param name="Claimed">The player has the items.</param>
/// <param name="Source">One of <see cref="CompensationSources"/>.</param>
/// <param name="SourceType">What it is for. A message with words of the server doesn't need it.</param>
/// <param name="Content">The items.</param>
/// <param name="CreatedAt">Unix time in seconds.</param>
/// <param name="UpdatedAt">Unix time in seconds.</param>
public sealed record Compensation(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("claimed")] bool Claimed,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("sourceType")] string SourceType,
    [property: JsonPropertyName("content")] CompensationContent Content,
    [property: JsonPropertyName("createdAt")] long CreatedAt,
    [property: JsonPropertyName("updatedAt")] long UpdatedAt);

/// <summary>The items of a <see cref="Compensation"/>.</summary>
public sealed record CompensationContent([property: JsonPropertyName("items")] IReadOnlyList<CompensationItem> Items);

/// <summary>An item of a <see cref="Compensation"/>.</summary>
/// <param name="GameAssetId">The item's asset id.</param>
/// <param name="Amount">How many.</param>
/// <param name="SubItems">What is in it, such as the parts of a weapon.</param>
public sealed record CompensationItem(
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("subItems")] IReadOnlyList<ItemAssetAmount> SubItems);

/// <summary>Values of <see cref="Compensation.Source"/>.</summary>
public static class CompensationSources
{
    public const string Unspecified = "COMPENSATION_SOURCE_TYPE_UNSPECIFIED";
}

/// <summary>Request of <see cref="ProgressionPaths.ClaimCompensations"/>.</summary>
/// <param name="CompensationIds">What to claim; the menu names one at a time.</param>
public sealed record ClaimCompensationsRequest([property: JsonPropertyName("compensationIds")] IReadOnlyList<string>? CompensationIds);

/// <summary>Response of <see cref="ProgressionPaths.ClaimCompensations"/>.</summary>
/// <param name="Changeset">The items the player got.</param>
/// <param name="Compensations">What was claimed.</param>
public sealed record ClaimCompensationsResponse(
    [property: JsonPropertyName("changeset")] Changeset Changeset,
    [property: JsonPropertyName("compensations")] IReadOnlyList<Compensation> Compensations);
