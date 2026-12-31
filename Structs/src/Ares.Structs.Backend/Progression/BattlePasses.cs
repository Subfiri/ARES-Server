using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>The Reward Passes among the definition tables. The members of the definitions start with a capital, unlike those of the other tables.</summary>
public sealed record BattlePassTable([property: JsonPropertyName("BattlePasses")] IReadOnlyList<BattlePassDescription> BattlePasses);

/// <summary>A Reward Pass: levels a player reaches with points, each with its reward.</summary>
/// <param name="AssetId">The item every pass names; its meaning is not known.</param>
/// <param name="BattlePassId">The pass's id.</param>
/// <param name="Cost">Always none.</param>
/// <param name="EndAt">When it ends, in Unix seconds.</param>
/// <param name="Kind">How rewards are claimed: <see cref="Auto"/> for by themselves.</param>
/// <param name="Pages">Its pages.</param>
/// <param name="ProgressItemGameAssetId">The currency of the points in this pass, which its entries cost.</param>
/// <param name="ProgressSourceItemGameAssetId">The currency players earn, which becomes points of the pass they chose.</param>
/// <param name="StartAt">When it starts, in Unix seconds.</param>
/// <param name="Tiers">Its tiers, each with the item whoever has it owns.</param>
public sealed record BattlePassDescription(
    [property: JsonPropertyName("AssetID")] long AssetId,
    [property: JsonPropertyName("BattlePassID")] long BattlePassId,
    [property: JsonPropertyName("Cost")] OfferCostPackage Cost,
    [property: JsonPropertyName("EndAt")] long EndAt,
    [property: JsonPropertyName("Kind")] string Kind,
    [property: JsonPropertyName("Pages")] IReadOnlyList<BattlePassPage> Pages,
    [property: JsonPropertyName("ProgressItemGameAssetID")] long ProgressItemGameAssetId,
    [property: JsonPropertyName("ProgressSourceItemGameAssetID")] long ProgressSourceItemGameAssetId,
    [property: JsonPropertyName("StartAt")] long StartAt,
    [property: JsonPropertyName("Tiers")] IReadOnlyList<BattlePassTier> Tiers)
{
    /// <summary>The <see cref="Kind"/> of a pass that gives its rewards without a click.</summary>
    public const string Auto = "AUTO";
}

/// <summary>A page of a Reward Pass.</summary>
/// <param name="Entries">Its rewards.</param>
/// <param name="PageId">The page's id.</param>
/// <param name="RequiredSpendAmount">What a player has to spend before it opens; always nothing.</param>
public sealed record BattlePassPage(
    [property: JsonPropertyName("Entries")] IReadOnlyList<BattlePassEntry> Entries,
    [property: JsonPropertyName("PageID")] long PageId,
    [property: JsonPropertyName("RequiredSpendAmount")] OfferCostPackage RequiredSpendAmount);

/// <summary>A reward of a Reward Pass.</summary>
/// <param name="Cost">The points it takes.</param>
/// <param name="EntryId">The entry's id.</param>
/// <param name="Level">Its level, from 1.</param>
/// <param name="Reward">What it gives.</param>
/// <param name="StyleAssetId">How its card looks; 0 for the usual look.</param>
/// <param name="Tier">See <see cref="BattlePassTiers"/>.</param>
public sealed record BattlePassEntry(
    [property: JsonPropertyName("Cost")] OfferCostPackage Cost,
    [property: JsonPropertyName("EntryID")] long EntryId,
    [property: JsonPropertyName("Level")] int Level,
    [property: JsonPropertyName("Reward")] QuestRewardPackage Reward,
    [property: JsonPropertyName("StyleAssetID")] long StyleAssetId,
    [property: JsonPropertyName("Tier")] string Tier);

/// <summary>A tier of a Reward Pass.</summary>
/// <param name="EndAt">When it ends, in Unix seconds.</param>
/// <param name="ItemGameAssetId">The item whoever has the tier owns.</param>
/// <param name="StartAt">When it starts, in Unix seconds.</param>
/// <param name="Tier">See <see cref="BattlePassTiers"/>.</param>
public sealed record BattlePassTier(
    [property: JsonPropertyName("EndAt")] long EndAt,
    [property: JsonPropertyName("ItemGameAssetId")] long ItemGameAssetId,
    [property: JsonPropertyName("StartAt")] long StartAt,
    [property: JsonPropertyName("Tier")] string Tier);

/// <summary>The tiers of Reward Passes.</summary>
public static class BattlePassTiers
{
    /// <summary>What everybody gets.</summary>
    public const string Free = "FREE";

    /// <summary>What only players get who bought it.</summary>
    public const string Premium = "PREMIUM";
}

/// <summary>A player's place in a Reward Pass.</summary>
/// <param name="BattlePassId">The pass.</param>
/// <param name="IsActive">The points the player earns go into it.</param>
/// <param name="ClaimedEntries">The rewards the player has.</param>
/// <param name="ClaimedPages">All its pages, also those the player has not reached.</param>
/// <param name="IsOwned">Always false, also for a player who bought the pass.</param>
/// <param name="OwnedTier">The player's tier, see <see cref="BattlePassTiers"/>.</param>
public sealed record BattlePassState(
    [property: JsonPropertyName("battlePassId")] long BattlePassId,
    [property: JsonPropertyName("isActive")] bool IsActive,
    [property: JsonPropertyName("claimedEntries")] IReadOnlyList<long> ClaimedEntries,
    [property: JsonPropertyName("claimedPages")] IReadOnlyList<long> ClaimedPages,
    [property: JsonPropertyName("isOwned")] bool IsOwned,
    [property: JsonPropertyName("ownedTier")] string OwnedTier);

/// <summary>Response of <c>GET /v1/pioneer/battlepass/list-battlepasses</c>.</summary>
public sealed record BattlePassesResponse([property: JsonPropertyName("battlePassStates")] IReadOnlyList<BattlePassState> BattlePassStates);

/// <summary>Request of <c>POST /v1/pioneer/battlepass/set-active</c>: the pass the player's points go into from now on.</summary>
public sealed record SetActiveBattlePassRequest([property: JsonPropertyName("battlePassId")] long BattlePassId);
