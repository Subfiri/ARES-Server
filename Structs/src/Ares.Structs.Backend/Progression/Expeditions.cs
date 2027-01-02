using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>Response of <c>GET /v1/pioneer/expeditions</c>.</summary>
public sealed record ExpeditionsResponse([property: JsonPropertyName("status")] ExpeditionStatus Status);

/// <summary>Where a player is with the Expedition.</summary>
/// <param name="State">See <see cref="ExpeditionStates"/>.</param>
/// <param name="CompletedExpeditions">How many Expeditions the player departed with.</param>
/// <param name="CurrentTier">The tier of the buff the player has (<see cref="ExpeditionRewardTier.TierId"/>); zero for none.</param>
/// <param name="NextTier">The tier the next departure gives.</param>
/// <param name="LastChanceWindowId">The window to leave with, by its season id; zero for the one that runs or comes next.</param>
public sealed record ExpeditionStatus(
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("completedExpeditions")] long CompletedExpeditions,
    [property: JsonPropertyName("currentTier")] long CurrentTier,
    [property: JsonPropertyName("nextTier")] long NextTier,
    [property: JsonPropertyName("lastChanceWindowId")] long LastChanceWindowId);

/// <summary>States of a player's Expedition.</summary>
public static class ExpeditionStates
{
    /// <summary>There is no Expedition.</summary>
    public const string Unspecified = "UNSPECIFIED";

    /// <summary>The caravan is not begun.</summary>
    public const string NotStarted = "NOT_STARTED";

    /// <summary>The caravan is being built.</summary>
    public const string InProgress = "IN_PROGRESS";

    /// <summary>The caravan is built, and the player can sign up.</summary>
    public const string Ready = "READY";

    /// <summary>The player signed up and leaves when the window closes.</summary>
    public const string Committed = "COMMITTED";

    /// <summary>The player signed up and the window is over: the game leaves now.</summary>
    public const string Depart = "DEPART";
}

/// <summary>Response of <c>GET /v1/pioneer/expeditions/catch-up</c>.</summary>
public sealed record ExpeditionCatchUpResponse([property: JsonPropertyName("availableBonuses")] IReadOnlyList<ExpeditionCatchUp> AvailableBonuses);

/// <summary>Something an earlier Expedition gave that the player can still get.</summary>
public sealed record ExpeditionCatchUp(
    [property: JsonPropertyName("projectAssetId")] long ProjectAssetId,
    [property: JsonPropertyName("bonusItemAssetId")] long BonusItemAssetId,
    [property: JsonPropertyName("amountClaimed")] long AmountClaimed,
    [property: JsonPropertyName("amountTotalClaimable")] long AmountTotalClaimable);

/// <summary>Request of the departure.</summary>
/// <param name="ResetQuests">The quests start over too; null when the body is of another request.</param>
public sealed record DepartRequest([property: JsonPropertyName("resetQuests")] bool? ResetQuests = null);

/// <summary>Request of <c>POST /v1/pioneer/expeditions/departed-counts</c>.</summary>
public sealed record DepartedCountsRequest([property: JsonPropertyName("tenancyUserIds")] IReadOnlyList<long>? TenancyUserIds = null);

/// <summary>Response of <c>POST /v1/pioneer/expeditions/departed-counts</c>.</summary>
public sealed record DepartedCountsResponse([property: JsonPropertyName("counts")] IReadOnlyList<DepartedCount> Counts);

/// <summary>How many Expeditions a player departed with.</summary>
/// <param name="TenancyUserId">The player. The member's name is a plural, but it holds one id.</param>
/// <param name="Count">How many.</param>
public sealed record DepartedCount(
    [property: JsonPropertyName("tenancyUserIds")] long TenancyUserId,
    [property: JsonPropertyName("count")] long Count);

/// <summary>When players sign up for an Expedition, which departs at the end.</summary>
public sealed record ExpeditionWindow(
    [property: JsonPropertyName("seasonId")] long SeasonId,
    [property: JsonPropertyName("startDate")] long StartDate,
    [property: JsonPropertyName("endDate")] long EndDate);

/// <summary>What departures give (<c>expeditions-config</c> of the game data).</summary>
public sealed record ExpeditionsConfig([property: JsonPropertyName("rewardTiers")] IReadOnlyList<ExpeditionRewardTier> RewardTiers);

/// <summary>The buff of so many departures in a row.</summary>
public sealed record ExpeditionRewardTier(
    [property: JsonPropertyName("tierID")] long TierId,
    [property: JsonPropertyName("orderIdx")] long OrderIndex,
    [property: JsonPropertyName("bonusEffects")] IReadOnlyList<BonusEffect> BonusEffects);

/// <summary>A buff: what it multiplies, and by how much.</summary>
/// <param name="Kind">See <see cref="BonusEffectKinds"/>.</param>
/// <param name="Amount">The factor, such as 1.05 for 5 % more.</param>
public sealed record BonusEffect(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("amount")] double Amount);

/// <summary>Kinds of buffs.</summary>
public static class BonusEffectKinds
{
    /// <summary>The experience of a raid.</summary>
    public const string Experience = "ROUND_XP_MULTIPLIER";

    /// <summary>What a repair restores: what the factor has above 1 is added to the durability it gives back.</summary>
    public const string Repair = "REPAIR_EFFECTIVENESS_MULTIPLIER";

    /// <summary>The materials Scrappy gathers.</summary>
    public const string Gathering = "ROUND_CRAFTING_MULTIPLIER";

    /// <summary>Every kind.</summary>
    public static IReadOnlyList<string> All { get; } = [Experience, Repair, Gathering];
}

/// <summary>Response of <c>GET /v1/pioneer/bonuses</c>.</summary>
public sealed record BonusesResponse(
    [property: JsonPropertyName("items")] IReadOnlyList<object> Items,
    [property: JsonPropertyName("effects")] IReadOnlyList<PlayerBonusEffect> Effects);

/// <summary>A buff a player has.</summary>
public sealed record PlayerBonusEffect(
    [property: JsonPropertyName("bonusId")] string BonusId,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("amount")] double Amount,
    [property: JsonPropertyName("isPending")] bool IsPending,
    [property: JsonPropertyName("source")] BonusSource Source);

/// <summary>Where a buff comes from.</summary>
public sealed record BonusSource(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("assetId")] long AssetId)
{
    /// <summary>The <see cref="Kind"/> of a departure.</summary>
    public const string Expedition = "EXPEDITION";
}
