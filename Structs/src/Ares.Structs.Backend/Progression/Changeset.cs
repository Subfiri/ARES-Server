using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>
/// Changes to a player's server-side state, returned by every reconcile/claim route.
/// Inventory changes contain full created/updated items and the instance ids of deleted items; offer changes contain
/// full created/updated transactions.
/// Other element types are not decoded yet.
/// </summary>
public sealed record Changeset(
    [property: JsonPropertyName("items")] ItemChanges Items,
    [property: JsonPropertyName("quests")] QuestChanges Quests,
    [property: JsonPropertyName("stats")] StatChanges Stats,
    [property: JsonPropertyName("offers")] OfferChanges Offers,
    [property: JsonPropertyName("projects")] ProjectChanges Projects,
    [property: JsonPropertyName("notifications")] IReadOnlyList<UnknownChangesetNotification> Notifications)
{
    /// <summary>A changeset with no changes.</summary>
    public static Changeset Empty { get; } = new(
        new ItemChanges([], [], []),
        new QuestChanges([], [], [], []),
        new StatChanges([]),
        new OfferChanges([], [], []),
        new ProjectChanges([], [], [], []),
        []);
}

public sealed record ItemChanges(
    [property: JsonPropertyName("created")] IReadOnlyList<InventoryItem> Created,
    [property: JsonPropertyName("updated")] IReadOnlyList<InventoryItem> Updated,
    [property: JsonPropertyName("deleted")] IReadOnlyList<string> Deleted);

/// <summary>Quests a change opened or moved on, and the goals whose amounts it set for the first time or changed.</summary>
public sealed record QuestChanges(
    [property: JsonPropertyName("created")] IReadOnlyList<CreatedQuest> Created,
    [property: JsonPropertyName("updated")] IReadOnlyList<UpdatedQuest> Updated,
    [property: JsonPropertyName("createdObjectives")] IReadOnlyList<ChangedQuestObjective> CreatedObjectives,
    [property: JsonPropertyName("updatedObjectives")] IReadOnlyList<ChangedQuestObjective> UpdatedObjectives);

public sealed record StatChanges(
    [property: JsonPropertyName("scopedPlayerStats")] IReadOnlyList<ScopedPlayerStats> ScopedPlayerStats);

/// <summary>Offer transactions a change created, updated or deleted; the element of a deletion is not decoded yet.</summary>
public sealed record OfferChanges(
    [property: JsonPropertyName("transactionsCreated")] IReadOnlyList<OfferTransaction> TransactionsCreated,
    [property: JsonPropertyName("transactionsUpdated")] IReadOnlyList<OfferTransaction> TransactionsUpdated,
    [property: JsonPropertyName("transactionsDeleted")] IReadOnlyList<UnknownDeletedOfferTransaction> TransactionsDeleted);

/// <summary>Projects a change began or moved on, and the goals whose amounts it set for the first time or changed.</summary>
public sealed record ProjectChanges(
    [property: JsonPropertyName("createdProjects")] IReadOnlyList<ChangedProject> CreatedProjects,
    [property: JsonPropertyName("updatedProjects")] IReadOnlyList<ChangedProject> UpdatedProjects,
    [property: JsonPropertyName("createdGoals")] IReadOnlyList<ChangedProjectGoal> CreatedGoals,
    [property: JsonPropertyName("updatedGoals")] IReadOnlyList<ChangedProjectGoal> UpdatedGoals);

/// <summary>Response of <c>POST /v1/pioneer/quests/reconcile</c>, <c>/accept</c> and <c>/complete</c>.</summary>
public sealed record ReconcileResponse([property: JsonPropertyName("changeset")] Changeset Changeset);

/// <summary>Response of <c>POST /v1/pioneer/store/reconcile</c> and <c>/purchase-embark-products</c>, with the products bought.</summary>
public sealed record StoreReconcileResponse(
    [property: JsonPropertyName("changeset")] Changeset Changeset,
    [property: JsonPropertyName("productIds")] IReadOnlyList<long> ProductIds)
{
    /// <summary>The player's place in the Reward Passes after a purchase; left out of a reconcile.</summary>
    [JsonPropertyName("battlePassStates")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BattlePassState>? BattlePassStates { get; init; }
}

/// <summary>Response of <c>POST /v1/pioneer/battlepass/reconcile</c>, <c>/autoclaim</c> and <c>/set-active</c>.</summary>
public sealed record BattlePassReconcileResponse(
    [property: JsonPropertyName("changeset")] Changeset Changeset,
    [property: JsonPropertyName("battlePassStates")] IReadOnlyList<BattlePassState> BattlePassStates);

/// <summary>Response of <c>POST /v1/pioneer/levels/auto-claim</c>.</summary>
public sealed record AutoClaimLevelsResponse(
    [property: JsonPropertyName("changeset")] Changeset Changeset,
    [property: JsonPropertyName("levels")] IReadOnlyList<LevelState> Levels);

/// <summary>Response of <c>GET /v1/pioneer/levels/list</c>.</summary>
public sealed record LevelsResponse([property: JsonPropertyName("levels")] IReadOnlyList<LevelState> Levels);

/// <summary>A player's progress in one level group.</summary>
public sealed record LevelState(
    [property: JsonPropertyName("groupId")] int GroupId,
    [property: JsonPropertyName("currentLevel")] int CurrentLevel,
    [property: JsonPropertyName("currentXp")] long CurrentXp,
    [property: JsonPropertyName("unclaimedRewards")] IReadOnlyList<UnknownReward> UnclaimedRewards);

/// <summary>Response of <c>GET /v1/pioneer/quests</c>.</summary>
public sealed record QuestsResponse([property: JsonPropertyName("quests")] IReadOnlyList<QuestState> Quests);

/// <summary>Whether the player has completed the first-start extraction.</summary>
public sealed record FtueResponse([property: JsonPropertyName("extracted")] bool Extracted);

/// <summary>Response of <c>GET /v1/pioneer/inventory</c>.</summary>
public sealed record InventoryResponse([property: JsonPropertyName("items")] IReadOnlyList<InventoryItem> Items);

/// <summary>Request of <c>POST /v1/pioneer/inventory/list</c>: whose inventories to send, by Embark user id.</summary>
public sealed record ListInventoriesRequest([property: JsonPropertyName("embarkUserIds")] IReadOnlyList<long>? EmbarkUserIds);

/// <summary>Response of <c>POST /v1/pioneer/inventory/list</c>.</summary>
public sealed record ListInventoriesResponse([property: JsonPropertyName("inventories")] IReadOnlyList<EmbarkUserInventory> Inventories);

/// <summary>One player's items in <see cref="ListInventoriesResponse"/>, as <see cref="InventoryResponse"/> holds them.</summary>
public sealed record EmbarkUserInventory(
    [property: JsonPropertyName("embarkUserId")] long EmbarkUserId,
    [property: JsonPropertyName("items")] IReadOnlyList<InventoryItem> Items);

/// <summary>Response of <c>POST /v1/pioneer/projects/list</c>.</summary>
public sealed record ProjectsResponse([property: JsonPropertyName("projects")] IReadOnlyList<PlayerProject> Projects);

public sealed record UnknownQuestObjective;

public sealed record UnknownDeletedOfferTransaction;

public sealed record UnknownChangesetNotification;

public sealed record UnknownReward;
