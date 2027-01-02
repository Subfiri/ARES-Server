using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>Response of <c>GET /v1/pioneer/game-data</c>: definition tables the client caches at startup.</summary>
public sealed record GameDataResponse(
    [property: JsonPropertyName("quest-descriptions")] QuestDescriptionTable QuestDescriptions,
    [property: JsonPropertyName("offer-descriptions")] OfferDescriptionTable OfferDescriptions,
    [property: JsonPropertyName("items-description")] ItemDescriptionTable ItemDescriptions,
    [property: JsonPropertyName("level-groups")] LevelGroupTable LevelGroups,
    [property: JsonPropertyName("skill-trees")] SkillTreeTable SkillTrees,
    [property: JsonPropertyName("codex")] CodexTable Codex,
    [property: JsonPropertyName("battlepass-description")] BattlePassTable BattlePasses,
    [property: JsonPropertyName("projects")] ProjectTable Projects)
{
    /// <summary>The Trials; null for none.</summary>
    [JsonPropertyName("mastery-objectives"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TrialTable? Trials { get; init; }

    /// <summary>The ranks of the Trials; null for none.</summary>
    [JsonPropertyName("ranks"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RankTable? Ranks { get; init; }

    /// <summary>The seasons of the Trials; null for none.</summary>
    [JsonPropertyName("seasons"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SeasonTable? Seasons { get; init; }

    /// <summary>What departures of an Expedition give; null for no Expeditions.</summary>
    [JsonPropertyName("expeditions-config"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ExpeditionsConfig? Expeditions { get; init; }
}

public sealed record OfferDescriptionTable(
    [property: JsonPropertyName("offerDescriptions")] IReadOnlyList<OfferDescription> OfferDescriptions);

/// <summary>
/// Something a player can buy, such as a trader's wares. A trader's screen lists the offers whose owner is
/// that trader's item asset, sorted by <see cref="OrderIndex"/>.
/// </summary>
/// <param name="OfferId">Key the purchase operation names the offer by.</param>
/// <param name="OfferType">Where the offer is sold, e.g. <c>NPC</c> for traders or <see cref="OfferTypes.Crafting"/>.</param>
/// <param name="Title">Internal title; the trade screen shows the reward item's own name.</param>
/// <param name="LocalizedDescription">Key into the client's offer description strings, or empty for none.</param>
/// <param name="OwnerGameAssetId">Item asset id of the trader or station selling the offer.</param>
/// <param name="DurationInSeconds">Time until bought items arrive; zero delivers them at once.</param>
/// <param name="IsVisible">Listed even when the player lacks <paramref name="RequiredItems"/>.</param>
/// <param name="RequiredItems">Items the player must own to buy the offer.</param>
/// <param name="CostPackage">Cost as read by stations and projects.</param>
/// <param name="Cost">Cost as read by the trade screen.</param>
/// <param name="RewardPackage">Items one purchase gives.</param>
/// <param name="OrderIndex">Position in the seller's list.</param>
/// <param name="StartDate">Unix seconds from which the offer is sold, or <see cref="NoDate"/>.</param>
/// <param name="EndDate">Unix seconds after which the offer expires, or <see cref="NoDate"/> for never.</param>
/// <param name="Limited">Stock per refresh period.</param>
public sealed record OfferDescription(
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("offerType")] string OfferType,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("localizedDescription")] string LocalizedDescription,
    [property: JsonPropertyName("ownerGameAssetId")] long OwnerGameAssetId,
    [property: JsonPropertyName("durationInSeconds")] long DurationInSeconds,
    [property: JsonPropertyName("isVisible")] bool IsVisible,
    [property: JsonPropertyName("requiredItems")] IReadOnlyList<OfferRequirement> RequiredItems,
    [property: JsonPropertyName("costPackage")] OfferCostPackage CostPackage,
    [property: JsonPropertyName("cost")] OfferCost Cost,
    [property: JsonPropertyName("rewardPackage")] OfferRewardPackage RewardPackage,
    [property: JsonPropertyName("orderIndex")] long OrderIndex,
    [property: JsonPropertyName("startDate")] long StartDate,
    [property: JsonPropertyName("endDate")] long EndDate,
    [property: JsonPropertyName("limited")] OfferLimit Limited)
{
    /// <summary>The client's empty date (its minimum date, 0001-01-01, in Unix seconds): no start and no end.</summary>
    public const long NoDate = -62135596800;
}

/// <summary>Values of <see cref="OfferDescription.OfferType"/>.</summary>
public static class OfferTypes
{
    /// <summary>What a station makes: recipes, and also research points, finished researches and weapon skins.</summary>
    public const string Crafting = "Crafting";
}

/// <summary>An item amount the player must own.</summary>
public sealed record OfferRequirement(
    [property: JsonPropertyName("itemGameAssetId")] long ItemGameAssetId,
    [property: JsonPropertyName("amount")] long Amount);

/// <summary>An offer's cost as a list of items.</summary>
public sealed record OfferCostPackage([property: JsonPropertyName("costItems")] IReadOnlyList<OfferCostItem> CostItems);

/// <summary>An item amount an offer costs, with the durability it is taken at.</summary>
public sealed record OfferCostItem(
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("durability")] double Durability);

/// <summary>What an offer costs per purchase. Other cost kinds are not decoded here.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "discriminant")]
[JsonDerivedType(typeof(ItemAmountsOfferCost), "itemAmounts")]
[JsonDerivedType(typeof(ItemScrapValueOfferCost), "itemScrapValue")]
public abstract record OfferCost;

/// <summary>A cost of fixed item amounts, taken from any stacks of those items.</summary>
public sealed record ItemAmountsOfferCost(
    [property: JsonPropertyName("itemAmounts")] IReadOnlyList<ItemAssetAmount> ItemAmounts) : OfferCost;

/// <summary>
/// A cost paid with items worth a total scrap value: the player picks stacks of accepted items until their value reaches
/// <paramref name="Value"/> per purchase. An item's value is its scrap value scaled by its durability, times the amount.
/// The offer's <see cref="OfferDescription.CostPackage"/> lists no items.
/// </summary>
/// <param name="ItemIds">Item assets accepted as payment.</param>
/// <param name="ItemTags">
/// Item display tags accepted as payment: an item whose display tags hold one of them, or a tag below one of them, is
/// accepted too.
/// </param>
/// <param name="Value">Scrap value one purchase needs.</param>
public sealed record ItemScrapValueOfferCost(
    [property: JsonPropertyName("itemIds")] IReadOnlyList<long> ItemIds,
    [property: JsonPropertyName("itemTags")] IReadOnlyList<string> ItemTags,
    [property: JsonPropertyName("value")] long Value) : OfferCost;

/// <summary>An amount of one item asset.</summary>
public sealed record ItemAssetAmount(
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("amount")] long Amount);

/// <summary>The items one purchase of an offer, or reaching a level, gives.</summary>
public sealed record OfferRewardPackage([property: JsonPropertyName("rewardedItems")] IReadOnlyList<OfferRewardedItem> RewardedItems)
{
    /// <summary>What it gives at random on top; null for nothing.</summary>
    [JsonPropertyName("randomRewards"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuestRandomRewards? RandomRewards { get; init; }
}

/// <summary>
/// An item an offer gives. An item whose <paramref name="AliasInstanceId"/> appears in another rewarded item's
/// <paramref name="Slots"/> is given inside that item.
/// </summary>
/// <param name="GameAssetId">Rewarded item asset.</param>
/// <param name="Amount">Amount per purchase.</param>
/// <param name="Durability">Durability of the given item.</param>
/// <param name="Slots">Alias ids of rewarded items placed in this item's slots.</param>
/// <param name="AliasInstanceId">Id other rewarded items name this one by.</param>
/// <param name="MaxAmount">Limit on the rewarded amount, or zero for none.</param>
/// <param name="HideInUi">Left out of the offer's reward list.</param>
public sealed record OfferRewardedItem(
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("durability")] double Durability,
    [property: JsonPropertyName("slots")] IReadOnlyList<string> Slots,
    [property: JsonPropertyName("aliasInstanceId")] string AliasInstanceId,
    [property: JsonPropertyName("maxAmount")] long MaxAmount,
    [property: JsonPropertyName("hideInUi")] bool HideInUi);

/// <summary>Stock of an offer: <paramref name="MaxAmount"/> purchases per <paramref name="RefreshInterval"/> seconds.</summary>
/// <param name="RefreshInterval">Seconds until the stock refills; zero never refills.</param>
/// <param name="MaxAmount">Purchases per period; zero for unlimited.</param>
public sealed record OfferLimit(
    [property: JsonPropertyName("refreshInterval")] long RefreshInterval,
    [property: JsonPropertyName("maxAmount")] long MaxAmount);

public sealed record ItemDescriptionTable(
    [property: JsonPropertyName("itemDescriptions")] IReadOnlyList<ItemDescription> ItemDescriptions);

/// <summary>Server-side definition of an item type.</summary>
public sealed record ItemDescription(
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("itemType")] string ItemType,
    [property: JsonPropertyName("maxAmount")] long MaxAmount,
    [property: JsonPropertyName("stackable")] bool Stackable,
    [property: JsonPropertyName("unique")] bool Unique,
    [property: JsonPropertyName("tags")] IReadOnlyList<string> Tags,
    [property: JsonPropertyName("groupIDs")] IReadOnlyList<long> GroupIds)
{
    /// <summary>Asset id of the base item, or zero when this definition has no base.</summary>
    [JsonPropertyName("baseGameAssetId")]
    public long BaseGameAssetId { get; init; }

    /// <summary>The item's quality level.</summary>
    [JsonPropertyName("qualityLevel")]
    public long QualityLevel { get; init; }

    /// <summary>Child-slot layout, when available.</summary>
    [JsonPropertyName("slotConfig"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ItemSlotConfiguration? SlotConfig { get; init; }

    /// <summary>What selling one item gives, or null when the item cannot be sold.</summary>
    [JsonPropertyName("scrap"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ItemScrapDescription? Scrap { get; init; }

    /// <summary>
    /// What recycling one item gives, or null when the item cannot be recycled. The menu offers to recycle an item only
    /// when the package has rewarded items, and shows each one times the recycled amount.
    /// </summary>
    [JsonPropertyName("recycle"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OfferRewardPackage? Recycle { get; init; }

    /// <summary>
    /// What upgrading one item into the next item of its chain costs, or null when the item has no upgrade. The menu
    /// offers the upgrade only when <see cref="ItemUpgradeDescription.NextItemGameAssetId"/> is set.
    /// </summary>
    [JsonPropertyName("upgrade"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ItemUpgradeDescription? Upgrade { get; init; }

    /// <summary>
    /// Every upgrade the player can choose for the item, the first being <see cref="Upgrade"/>; null when the item has no
    /// choice of upgrades.
    /// </summary>
    [JsonPropertyName("upgrades"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ItemUpgradeDescription>? Upgrades { get; init; }

    /// <summary>What repairing the item costs and restores, or null when the item cannot be repaired.</summary>
    [JsonPropertyName("repair"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ItemRepairDescription? Repair { get; init; }
}

/// <summary>One repair of an item.</summary>
/// <param name="CostPackage">What the repair costs.</param>
/// <param name="DurabilityReward">The durability it restores, as a share of a new item's.</param>
public sealed record ItemRepairDescription(
    [property: JsonPropertyName("costPackage")] OfferCostPackage CostPackage,
    [property: JsonPropertyName("durabilityReward")] double DurabilityReward);

/// <summary>An item's upgrade into the next item of its chain.</summary>
/// <param name="NextItemGameAssetId">Item asset the upgraded item becomes.</param>
/// <param name="CostPackage">Cost as read by the menu's upgrade confirmation.</param>
/// <param name="Cost">The cost as the trade screen reads it: fixed item amounts, or a scrap value in accepted items.</param>
/// <param name="Requirements">Items and projects the player must own first.</param>
public sealed record ItemUpgradeDescription(
    [property: JsonPropertyName("nextItemGameAssetId")] long NextItemGameAssetId,
    [property: JsonPropertyName("costPackage")] OfferCostPackage CostPackage,
    [property: JsonPropertyName("cost")] OfferCost Cost,
    [property: JsonPropertyName("requirements")] ItemUpgradeRequirements Requirements);

/// <summary>What the player must own before an upgrade.</summary>
/// <param name="ItemRequirements">Item amounts the player must own.</param>
/// <param name="ProjecRequirements">Projects the player must have completed.</param>
public sealed record ItemUpgradeRequirements(
    [property: JsonPropertyName("itemRequirements")] IReadOnlyList<ItemAssetAmount> ItemRequirements,
    [property: JsonPropertyName("projecRequirements")] IReadOnlyList<ProjectRequirement> ProjecRequirements);

/// <summary>A project the player must have completed.</summary>
public sealed record ProjectRequirement([property: JsonPropertyName("gameAssetId")] long GameAssetId);

/// <summary>
/// What selling an item gives. The menu shows the coins of <paramref name="RewardPackage"/> as the item's value and
/// offers to sell it only when the package has rewarded items.
/// </summary>
/// <param name="RewardPackage">Items one sold item gives at full durability.</param>
public sealed record ItemScrapDescription([property: JsonPropertyName("rewardPackage")] OfferRewardPackage RewardPackage);

public sealed record LevelGroupTable([property: JsonPropertyName("groups")] IReadOnlyList<LevelGroup> Groups);

/// <summary>A progression track (e.g. player level) and its levels.</summary>
/// <param name="GroupId">Id the levels and the player's <see cref="LevelState"/> name the track by.</param>
/// <param name="Name">Name of the track.</param>
/// <param name="XpItemGameAssetId">Item whose owned amount is the player's progress in the track.</param>
/// <param name="TrackingItemId">Item the client finds the track by.</param>
/// <param name="TrackingPlayerStat">Player stat the track follows; not decoded yet.</param>
/// <param name="Levels">The levels, from level 1.</param>
public sealed record LevelGroup(
    [property: JsonPropertyName("groupId")] int GroupId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("xpItemGameAssetId")] long XpItemGameAssetId,
    [property: JsonPropertyName("trackingItemId")] long TrackingItemId,
    [property: JsonPropertyName("trackingPlayerStat")] UnknownTrackingPlayerStat TrackingPlayerStat,
    [property: JsonPropertyName("levels")] IReadOnlyList<LevelDefinition> Levels);

/// <summary>One level of a <see cref="LevelGroup"/>.</summary>
/// <param name="Level">The level, from 1; a player below the first one is at level 0.</param>
/// <param name="GroupId">The level's group.</param>
/// <param name="AbsoluteAmountRequired">Total amount of the group's item the level needs.</param>
/// <param name="RelativeAmountRequired">Amount it needs on top of the level before.</param>
/// <param name="Reward">What reaching the level gives.</param>
public sealed record LevelDefinition(
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("groupId")] int GroupId,
    [property: JsonPropertyName("absoluteAmountRequired")] long AbsoluteAmountRequired,
    [property: JsonPropertyName("relativeAmountRequired")] long RelativeAmountRequired,
    [property: JsonPropertyName("reward")] OfferRewardPackage Reward);

/// <summary>
/// Tracking item asset ids the client looks up level groups by during user-data sync
/// (<c>TrySyncUserDataService</c> → <c>FindItemLevelGroupId</c>), besides the experience item, whose id is in the game
/// data. The client auto-claims the levels of the groups it finds, and that sync step ends only when it finds one.
/// </summary>
public static class SyncedLevelTrackingItems
{
    /// <summary>The item that counts the raids a player has played.</summary>
    public const long RoundsPlayed = -1869396984;

    /// <summary>The item that counts the raids a player has extracted from.</summary>
    public const long RoundsExtracted = 573822120;
}

/// <summary>
/// Persistence currency asset ids for Reward Pass and expedition progression tracks decoded from the game Paks
/// (<c>DA_Persistence_Currency_*</c> assets).
/// </summary>
public static class RewardPassTrackingItems
{
    /// <summary><c>DA_Persistence_Currency_BattlePassPoints</c> (<c>Online.Item.CraftingPart.Currency.BattlePassPoints</c>).</summary>
    public const long BattlePassPoints = 1979925731;

    /// <summary><c>DA_Persistence_Currency_BaseRewardPassPoints</c> (<c>Online.Item.CraftingPart.Currency.BaseRewardPassPoints</c>).</summary>
    public const long BaseRewardPassPoints = -1430705425;

    /// <summary><c>DA_Persistence_Currency_LegacyRewardPassPoints</c> (<c>Online.Item.CraftingPart.Currency.LegacyRewardPassPoints</c>).</summary>
    public const long LegacyRewardPassPoints = -691510602;

    /// <summary><c>DA_Persistence_Currency_FrozenTrailRewardPassPoints</c> (<c>Online.Item.CraftingPart.Currency.FrozenTrailRewarPassPoints</c>).</summary>
    public const long FrozenTrailRewardPassPoints = -1739142570;

    /// <summary><c>DA_Persistence_Currency_FlickeringFlamesRewardPassPoints</c> (<c>Online.Item.CraftingPart.Currency.FlickeringFlameslRewarPassPoints</c>).</summary>
    public const long FlickeringFlamesRewardPassPoints = -1416133629;

    /// <summary><c>DA_Persistence_Currency_MilestonePoints</c> (<c>Online.Item.CraftingPart.Currency.MilestonePoints</c>).</summary>
    public const long MilestonePoints = 1210921538;

    /// <summary><c>DA_Persistence_Currency_ExpeditionReward</c> (<c>Online.Item.CraftingPart.Currency.ExpeditionReward</c>).</summary>
    public const long ExpeditionReward = -265967374;
}

public sealed record UnknownTrackingPlayerStat;
