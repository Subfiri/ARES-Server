using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>States of a player's quest.</summary>
public static class QuestStatuses
{
    /// <summary>Open, but not accepted yet.</summary>
    public const string Awaiting = "AWAITING";

    /// <summary>The player works on it, or can hand it in.</summary>
    public const string Accepted = "ACCEPTED";

    /// <summary>Handed in, with its reward.</summary>
    public const string Completed = "COMPLETED";
}

/// <summary>How far a player is with one goal of a quest.</summary>
/// <param name="Amount">How much of the goal is done.</param>
/// <param name="GameAssetId">The goal's node in the quest's definition.</param>
public sealed record QuestObjectiveState(
    [property: JsonPropertyName("amount")] int Amount,
    [property: JsonPropertyName("gameAssetId")] int GameAssetId);

/// <summary>Request of <c>POST /v1/pioneer/quests/accept</c> and <c>/complete</c>.</summary>
/// <param name="InstanceId">The player's own id of the quest.</param>
public sealed record QuestRequest([property: JsonPropertyName("instanceId")] string? InstanceId);

/// <summary>Request to swap a feat for another one.</summary>
/// <param name="QuestInstanceId">The player's own id of the feat.</param>
public sealed record RerollQuestRequest([property: JsonPropertyName("questInstanceId")] string? QuestInstanceId);

/// <summary>What swapping a feat costs, and how often the player still may today.</summary>
/// <param name="RerollsRemainingToday">How many swaps are left. The menu offers none at zero.</param>
/// <param name="CostGameAssetId">The item a swap costs; zero for none.</param>
/// <param name="CostAmount">How much of it.</param>
public sealed record QuestRerollCost(
    [property: JsonPropertyName("rerollsRemainingToday")] long RerollsRemainingToday,
    [property: JsonPropertyName("costGameAssetId")] long CostGameAssetId,
    [property: JsonPropertyName("costAmount")] long CostAmount);

/// <summary>Reply to <see cref="RerollQuestRequest"/>.</summary>
/// <param name="Changeset">The feat that came instead.</param>
/// <param name="NextCost">What the next swap costs.</param>
public sealed record RerollQuestResponse(
    [property: JsonPropertyName("changeset")] Changeset Changeset,
    [property: JsonPropertyName("nextCost")] QuestRerollCost NextCost);

/// <summary>A quest a change opened.</summary>
/// <param name="QuestInstanceId">The player's own id of the quest.</param>
/// <param name="QuestGameAssetId">The quest's definition.</param>
/// <param name="QuestState">See <see cref="QuestStatuses"/>.</param>
/// <param name="QuestEtag">Version of the quest.</param>
/// <param name="ExpiresAt">When the quest goes away; zero for never.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record CreatedQuest(
    [property: JsonPropertyName("questInstanceId")] string QuestInstanceId,
    [property: JsonPropertyName("questGameAssetId")] int QuestGameAssetId,
    [property: JsonPropertyName("questState")] string QuestState,
    [property: JsonPropertyName("questEtag")] string QuestEtag,
    [property: JsonPropertyName("expiresAt")] long ExpiresAt,
    [property: JsonPropertyName("updatedAt")] long UpdatedAt);

/// <summary>A quest a change moved to another state.</summary>
/// <param name="QuestInstanceId">The player's own id of the quest.</param>
/// <param name="QuestState">See <see cref="QuestStatuses"/>.</param>
/// <param name="QuestEtag">Version of the quest.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record UpdatedQuest(
    [property: JsonPropertyName("questInstanceId")] string QuestInstanceId,
    [property: JsonPropertyName("questState")] string QuestState,
    [property: JsonPropertyName("questEtag")] string QuestEtag,
    [property: JsonPropertyName("updatedAt")] long UpdatedAt);

/// <summary>A goal whose amount a change set.</summary>
/// <param name="QuestInstanceId">The player's own id of the goal's quest.</param>
/// <param name="Amount">How much of the goal is done.</param>
/// <param name="GameAssetId">The goal's node in the quest's definition.</param>
public sealed record ChangedQuestObjective(
    [property: JsonPropertyName("questInstanceId")] string QuestInstanceId,
    [property: JsonPropertyName("amount")] int Amount,
    [property: JsonPropertyName("gameAssetId")] int GameAssetId);

/// <summary>A quest of the player that must be in a state before another one opens.</summary>
/// <param name="QuestInstanceId">The player's own id of the quest that comes first.</param>
/// <param name="RequiredState">The state it must be in, see <see cref="QuestStatuses"/>.</param>
public sealed record QuestInstanceEdge(
    [property: JsonPropertyName("questInstanceId")] string QuestInstanceId,
    [property: JsonPropertyName("requiredState")] string RequiredState);

/// <summary>A player's quest.</summary>
/// <param name="GameAssetId">The quest's definition.</param>
/// <param name="InstanceId">The player's own id of the quest, a UUID: requests name it by this.</param>
/// <param name="State">See <see cref="QuestStatuses"/>.</param>
/// <param name="Objectives">The goals with progress.</param>
/// <param name="Edges">The quests before it.</param>
/// <param name="ETag">Version of the quest.</param>
/// <param name="ExpiresAt">When the quest goes away; zero for never.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record QuestState(
    [property: JsonPropertyName("gameAssetId")] int GameAssetId,
    [property: JsonPropertyName("instanceId")] string InstanceId,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("objectives")] IReadOnlyList<QuestObjectiveState> Objectives,
    [property: JsonPropertyName("edges")] IReadOnlyList<QuestInstanceEdge> Edges,
    [property: JsonPropertyName("etag")] string ETag,
    [property: JsonPropertyName("expiresAt")] long ExpiresAt,
    [property: JsonPropertyName("updatedAt")] long UpdatedAt);
