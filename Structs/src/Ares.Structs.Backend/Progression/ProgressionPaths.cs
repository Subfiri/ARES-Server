namespace Ares.Structs.Backend.Progression;

/// <summary>Request paths of the progression API: definitions, inventory, quests, levels and seasonal content.</summary>
public static class ProgressionPaths
{
    /// <summary><c>GET</c>; reply <see cref="GameDataResponse"/>.</summary>
    public const string GameData = "/v1/pioneer/game-data";

    /// <summary><c>POST</c>; reply <see cref="StoreResponse"/>.</summary>
    public const string GameDataStore = "/v1/pioneer/game-data/store/v2";

    /// <summary><c>GET</c>; reply <see cref="InventoryResponse"/>.</summary>
    public const string Inventory = "/v1/pioneer/inventory";

    /// <summary>
    /// <c>POST</c> with an empty body when the player's loadout changed, for their party members to fetch it again; reply
    /// <see cref="EmptyResponse"/>.
    /// </summary>
    public const string PartyInventory = "/v1/pioneer/inventory/party";

    /// <summary><c>POST</c> <see cref="ListInventoriesRequest"/>; reply <see cref="ListInventoriesResponse"/>.</summary>
    public const string ListInventories = "/v1/pioneer/inventory/list";

    /// <summary><c>POST</c> <see cref="InventoryOperationsRequest"/>; reply <see cref="InventoryOperationsResponse"/>.</summary>
    public const string BatchOperation = "/v1/pioneer/v1/batch-operation";

    /// <summary><c>POST</c> <see cref="UpgradeInventoryItemRequest"/>; reply <see cref="UpgradeInventoryItemResponse"/>.</summary>
    public const string UpgradeInventoryItem = "/v1/pioneer/inventory/upgrade";

    /// <summary><c>POST</c> <see cref="AcceptOfferRequest"/>; reply <see cref="InventoryOperationsResponse"/>.</summary>
    public const string AcceptOffer = "/v1/pioneer/offers/accept";

    /// <summary><c>POST</c> <see cref="AcceptBuildOfferRequest"/>; reply <see cref="AcceptBuildOfferResponse"/>.</summary>
    public const string AcceptBuildOffer = "/v1/pioneer/offers/accept-build";

    /// <summary>
    /// <c>POST</c> without a body when the player collects what Scrappy gathered; reply
    /// <see cref="ClaimRoundCraftingOffersResponse"/>.
    /// </summary>
    public const string ClaimRoundCraftingOffers = "/v1/pioneer/stateful-offers/claim-round-crafting-offers";

    /// <summary><c>POST</c> <see cref="UpgradeSkillRequest"/>; reply <see cref="InventoryOperationsResponse"/>.</summary>
    public const string UpgradeSkill = "/v1/pioneer/skill-tree/upgrade-skill";

    /// <summary><c>POST</c> without a body: takes back every point the player spent; reply <see cref="InventoryOperationsResponse"/>.</summary>
    public const string RefundSkills = "/v1/pioneer/skill-tree/refund";

    /// <summary><c>GET</c>; reply <see cref="QuestsResponse"/>.</summary>
    public const string Quests = "/v1/pioneer/quests";

    /// <summary><c>GET</c>; reply <see cref="FtueResponse"/>.</summary>
    public const string Ftue = "/v1/pioneer/ftue";

    /// <summary><c>GET</c>; reply <see cref="PcCafeEventResponse"/>.</summary>
    public const string PcCafeList = "/v1/pioneer/pc-cafe/list";

    /// <summary><c>POST</c>; reply <see cref="ReconcileResponse"/>.</summary>
    public const string ReconcileQuests = "/v1/pioneer/quests/reconcile";

    /// <summary><c>POST</c>; body <see cref="QuestRequest"/>, reply <see cref="ReconcileResponse"/>.</summary>
    public const string AcceptQuest = "/v1/pioneer/quests/accept";

    /// <summary><c>POST</c>; body <see cref="QuestRequest"/>, reply <see cref="ReconcileResponse"/>. The path is assumed after <see cref="AcceptQuest"/>.</summary>
    public const string CompleteQuest = "/v1/pioneer/quests/complete";

    /// <summary><c>POST</c>; body <see cref="RerollQuestRequest"/>, reply <see cref="RerollQuestResponse"/>. The path is assumed after <see cref="AcceptQuest"/>.</summary>
    public const string RerollQuest = "/v1/pioneer/quests/reroll";

    /// <summary><c>GET</c>; reply <see cref="Progression.QuestRerollCost"/>.</summary>
    public const string QuestRerollCost = "/v1/pioneer/quests/reroll-cost";

    /// <summary><c>GET</c>; reply <see cref="CodexEntriesResponse"/>.</summary>
    public const string CodexEntries = "/v1/pioneer/codex/entries/list";

    /// <summary><c>POST</c>; reply <see cref="ProjectsResponse"/>.</summary>
    public const string Projects = "/v1/pioneer/projects/list";

    /// <summary><c>POST</c> <see cref="ProjectRequest"/>; reply <see cref="ProjectChangeResponse"/>.</summary>
    public const string StartProject = "/v1/pioneer/projects/start";

    /// <summary><c>POST</c> <see cref="ProjectRequest"/>; reply <see cref="ProjectChangeResponse"/>.</summary>
    public const string CommitProjectItems = "/v1/pioneer/projects/commit-items";

    /// <summary><c>POST</c> <see cref="ProjectRequest"/>; reply <see cref="ProjectChangeResponse"/>.</summary>
    public const string CompleteProjectStep = "/v1/pioneer/projects/complete-step";

    /// <summary><c>GET</c>; reply <see cref="LevelsResponse"/>.</summary>
    public const string Levels = "/v1/pioneer/levels/list";

    /// <summary><c>POST</c>; reply <see cref="AutoClaimLevelsResponse"/>.</summary>
    public const string AutoClaimLevels = "/v1/pioneer/levels/auto-claim";

    /// <summary><c>POST</c>; reply <see cref="StoreReconcileResponse"/>.</summary>
    public const string ReconcileStore = "/v1/pioneer/store/reconcile";

    /// <summary><c>POST</c> <see cref="PurchaseProductsRequest"/>; reply <see cref="StoreReconcileResponse"/>.</summary>
    public const string PurchaseProducts = "/v1/pioneer/store/purchase-embark-products";

    /// <summary><c>GET</c>; reply format not decoded yet.</summary>
    public const string MicrosoftStoreAccessToken = "/v1/pioneer/store/get-microsoft-store-access-token";

    /// <summary><c>GET</c>; reply <see cref="BattlePassesResponse"/>.</summary>
    public const string BattlePasses = "/v1/pioneer/battlepass/list-battlepasses";

    /// <summary><c>POST</c>; reply <see cref="BattlePassReconcileResponse"/>.</summary>
    public const string ReconcileBattlePass = "/v1/pioneer/battlepass/reconcile";

    /// <summary><c>POST</c>; reply <see cref="BattlePassReconcileResponse"/>.</summary>
    public const string AutoClaimBattlePass = "/v1/pioneer/battlepass/autoclaim";

    /// <summary><c>POST</c>; body <see cref="SetActiveBattlePassRequest"/>, reply <see cref="BattlePassReconcileResponse"/>.</summary>
    public const string SetActiveBattlePass = "/v1/pioneer/battlepass/set-active";

    /// <summary><c>GET</c>; reply <see cref="ExpeditionsResponse"/>.</summary>
    public const string Expeditions = "/v1/pioneer/expeditions";

    /// <summary>
    /// What the paths of the other requests about Expeditions start with. The one of the departure (<c>POST</c> <see cref="DepartRequest"/>,
    /// reply an empty object) is not known, so it is told by its body.
    /// </summary>
    public const string OtherExpeditions = Expeditions + "/";

    /// <summary><c>GET</c>; reply <see cref="ExpeditionCatchUpResponse"/>.</summary>
    public const string ExpeditionsCatchUp = OtherExpeditions + "catch-up";

    /// <summary><c>POST</c> <see cref="DepartedCountsRequest"/>; reply <see cref="DepartedCountsResponse"/>.</summary>
    public const string ExpeditionsDepartedCounts = OtherExpeditions + "departed-counts";

    /// <summary><c>GET</c>; reply <see cref="CompensationsResponse"/>.</summary>
    public const string Compensations = "/v1/pioneer/compensations";

    /// <summary>
    /// <c>POST</c> <see cref="ClaimCompensationsRequest"/>; reply <see cref="ClaimCompensationsResponse"/>. The path is a guess after the others here: no
    /// client has been seen claiming yet.
    /// </summary>
    public const string ClaimCompensations = "/v1/pioneer/compensations/claim";

    /// <summary><c>GET</c>; reply <see cref="TimedOfferTransactionsResponse"/>.</summary>
    public const string TimedOfferTransactions = "/v1/pioneer/timed-offers/transactions";

    /// <summary><c>GET</c>; reply <see cref="TrialsResponse"/>.</summary>
    public const string MasteryObjectives = "/v1/pioneer/mastery/objectives";

    /// <summary><c>GET</c>; reply <see cref="LeagueResponse"/>.</summary>
    public const string League = "/v1/pioneer/league";

    /// <summary><c>GET</c>; reply <see cref="LeagueProfilesResponse"/>.</summary>
    public const string LeagueProfiles = "/v1/pioneer/league/profiles";

    /// <summary><c>POST</c> <see cref="RanksRequest"/>; reply <see cref="RanksResponse"/>.</summary>
    public const string Ranks = "/v1/pioneer/rank/list";

    /// <summary><c>GET</c>; reply <see cref="SeasonalRewardsResponse"/>.</summary>
    public const string SeasonalRewards = "/v1/pioneer/seasonal-rewards";

    /// <summary><c>GET</c>; reply <see cref="BonusesResponse"/>.</summary>
    public const string Bonuses = "/v1/pioneer/bonuses";

    /// <summary><c>GET</c>; reply format not decoded yet.</summary>
    public const string CommunityEvent = "/v1/pioneer/community-event";

    /// <summary><c>POST</c> <see cref="PlayerStatsRequest"/>; reply <see cref="PlayerStatsResponse"/>.</summary>
    public const string PlayerStats = "/v1/pioneer/stats/player-v2";

    /// <summary>
    /// <c>GET</c> with the query <c>pageSize</c>, <c>roundsSince</c> (a time, whose format is not decoded yet) and from the second
    /// page on <c>pageToken</c>; reply <see cref="RoundStatsResponse"/>.
    /// </summary>
    public const string RoundStats = "/v1/pioneer/stats/rounds-v2";
}
