using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

public sealed record ProjectTable([property: JsonPropertyName("projects")] IReadOnlyList<ProjectDescription> Projects)
{
    /// <summary>When Expeditions depart; null for none.</summary>
    [JsonPropertyName("expeditionWindows"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ExpeditionWindow>? ExpeditionWindows { get; init; }
}

/// <summary>
/// The definition of a project: steps a player finishes one after the other, by giving items away and with quests. Texts are keys into the
/// backend's project strings (<see cref="Platform.LocalizationNamespaces.Projects"/>).
/// </summary>
/// <param name="Id">The project's id.</param>
/// <param name="DataAssetId">The game's own asset of the project, with its pictures.</param>
/// <param name="ProjectType">See <see cref="ProjectTypes"/>.</param>
/// <param name="StartDate">When it opens, in Unix seconds.</param>
/// <param name="EndDate">When it closes, in Unix seconds.</param>
/// <param name="Phases">Groups of steps, in order.</param>
/// <param name="Rewards">What the last step gives on top.</param>
public sealed record ProjectDescription(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("dataAssetId")] long DataAssetId,
    [property: JsonPropertyName("projectType")] string ProjectType,
    [property: JsonPropertyName("startDate")] long StartDate,
    [property: JsonPropertyName("endDate")] long EndDate,
    [property: JsonPropertyName("phases")] IReadOnlyList<ProjectPhase> Phases,
    [property: JsonPropertyName("rewards")] QuestRewardPackage Rewards)
{
    /// <summary>Text key of the name.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    /// <summary>Text key of the line below the name.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = "";

    /// <summary>Text key of the text on the project's own page.</summary>
    [JsonPropertyName("longDescription")]
    public string LongDescription { get; init; } = "";

    /// <summary>Text key of the headline once the project is done.</summary>
    [JsonPropertyName("completedTitle")]
    public string CompletedTitle { get; init; } = "";

    /// <summary>Text key of the text once the project is done.</summary>
    [JsonPropertyName("completedDescription")]
    public string CompletedDescription { get; init; } = "";

    /// <summary>The pages behind the project's question mark.</summary>
    [JsonPropertyName("aboutInfo")]
    public ProjectAbout AboutInfo { get; init; } = new([]);

    /// <summary>What the player needs before the project opens; null for nothing.</summary>
    [JsonPropertyName("requirements"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ItemUpgradeRequirements? Requirements { get; init; }

    /// <summary>The video of the project's start; none is known.</summary>
    [JsonPropertyName("startVideoSources")]
    public ProjectVideo StartVideoSources { get; init; } = new();

    /// <summary>The video of the project's opening; none is known.</summary>
    [JsonPropertyName("unlockVideoSources")]
    public ProjectVideo UnlockVideoSources { get; init; } = new();
}

/// <summary>Kinds of projects.</summary>
public static class ProjectTypes
{
    /// <summary>One that stays.</summary>
    public const string General = "GENERAL";

    /// <summary>One of an event.</summary>
    public const string Seasonal = "SEASONAL";

    /// <summary>An Expedition: its last step signs the player up to depart.</summary>
    public const string Expedition = "EXPEDITION";
}

/// <summary>The pages that explain a project.</summary>
public sealed record ProjectAbout([property: JsonPropertyName("pages")] IReadOnlyList<ProjectAboutPage> Pages);

/// <summary>A page that explains a project, by text keys.</summary>
public sealed record ProjectAboutPage(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description);

/// <summary>A video of a project.</summary>
/// <param name="GenericMediaAssetId">The game's asset of the video; null for no video.</param>
public sealed record ProjectVideo(
    [property: JsonPropertyName("genericMediaAssetId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? GenericMediaAssetId = null);

/// <summary>A group of steps of a project.</summary>
public sealed record ProjectPhase(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("steps")] IReadOnlyList<ProjectStep> Steps)
{
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    [JsonPropertyName("description")]
    public string Description { get; init; } = "";
}

/// <summary>A step of a project.</summary>
/// <param name="Id">The step's id.</param>
/// <param name="Goals">What it takes.</param>
/// <param name="RewardPackage">What finishing it gives.</param>
public sealed record ProjectStep(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("goals")] IReadOnlyList<ProjectGoal> Goals,
    [property: JsonPropertyName("rewardPackage")] QuestRewardPackage RewardPackage)
{
    /// <summary>Text key of its name.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    /// <summary>Text key of what it is about.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = "";

    /// <summary>The video that plays when it is finished: the asset of <see cref="CompletionVideoSources"/>; null for none.</summary>
    [JsonPropertyName("completionVideo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? CompletionVideo { get; init; }

    /// <summary>The video that plays when it is finished.</summary>
    [JsonPropertyName("completionVideoSources")]
    public ProjectVideo CompletionVideoSources { get; init; } = new();
}

/// <summary>A goal of a project's step.</summary>
/// <param name="Id">The goal's id.</param>
/// <param name="GoalType">See <see cref="ProjectGoalTypes"/>.</param>
/// <param name="Amount">How many of the targets it takes, or the coins they have to be worth.</param>
/// <param name="TargetIds">The items it takes or the quests to complete, by asset id.</param>
/// <param name="RewardPackage">What reaching it gives.</param>
public sealed record ProjectGoal(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("goalType")] string GoalType,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("targetIds")] IReadOnlyList<long> TargetIds,
    [property: JsonPropertyName("rewardPackage")] QuestRewardPackage RewardPackage)
{
    /// <summary>The step needs it.</summary>
    [JsonPropertyName("required")]
    public bool Required { get; init; } = true;

    /// <summary>It can be reached again for its reward; no known goal can.</summary>
    [JsonPropertyName("canRepeat")]
    public bool CanRepeat { get; init; }

    /// <summary>
    /// How often it gives its reward: once, or zero for a goal without one. The goal of an Expedition's departure gives it for each objective
    /// of its quest.
    /// </summary>
    [JsonPropertyName("maxRewards")]
    public int MaxRewards { get; init; }

    /// <summary>The display tags of the items a <see cref="ProjectGoalTypes.ContributeValue"/> goal takes; a tag counts for those below it too.</summary>
    [JsonPropertyName("targetTags"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? TargetTags { get; init; }

    /// <summary>Text key of what a <see cref="ProjectGoalTypes.ContributeValue"/> goal takes.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";
}

/// <summary>Kinds of goals of a project.</summary>
public static class ProjectGoalTypes
{
    /// <summary>Give away items.</summary>
    public const string ContributeItems = "CONTRIBUTE_AMOUNT_OF_ITEMS";

    /// <summary>Give away items until they are worth enough coins.</summary>
    public const string ContributeValue = "CONTRIBUTE_VALUE_OF_ITEMS";

    /// <summary>Complete quests, which only the project has.</summary>
    public const string CompleteQuests = "COMPLETE_QUESTS";
}

/// <summary>States of a player's project and of its goals.</summary>
public static class ProjectStates
{
    public const string InProgress = "IN_PROGRESS";
    public const string Completed = "COMPLETED";

    /// <summary>An Expedition the player departed with.</summary>
    public const string Departed = "DEPARTED";
}

/// <summary>A project the player has begun.</summary>
/// <param name="ProjectId">The player's own id of it.</param>
/// <param name="ProjectAssetId">The project.</param>
/// <param name="State">See <see cref="ProjectStates"/>.</param>
/// <param name="Goals">The goals the player got further in.</param>
public sealed record PlayerProject(
    [property: JsonPropertyName("projectId")] string ProjectId,
    [property: JsonPropertyName("projectAssetId")] int ProjectAssetId,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("goals")] IReadOnlyList<PlayerProjectGoal> Goals);

/// <summary>How far the player is in a goal of a project.</summary>
/// <param name="GoalId">The player's own id of it.</param>
/// <param name="GoalAssetId">The goal.</param>
/// <param name="Amount">How much of it is done.</param>
/// <param name="State">See <see cref="ProjectStates"/>.</param>
public sealed record PlayerProjectGoal(
    [property: JsonPropertyName("goalId")] string GoalId,
    [property: JsonPropertyName("goalAssetId")] int GoalAssetId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("state")] string State);

/// <summary>A project that began or moved on, in a <see cref="ProjectChanges"/>.</summary>
public sealed record ChangedProject(
    [property: JsonPropertyName("projectId")] string ProjectId,
    [property: JsonPropertyName("projectAssetId")] int ProjectAssetId,
    [property: JsonPropertyName("state")] string State);

/// <summary>A goal that began or moved on, in a <see cref="ProjectChanges"/>.</summary>
public sealed record ChangedProjectGoal(
    [property: JsonPropertyName("projectId")] string ProjectId,
    [property: JsonPropertyName("goalId")] string GoalId,
    [property: JsonPropertyName("goalAssetId")] int GoalAssetId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("state")] string State);

/// <summary>
/// Request of <c>POST /v1/pioneer/projects/start</c>, <c>/commit-items</c> and <c>/complete-step</c>. Only the start names the project by its
/// asset; from then on the client names it by the player's own id.
/// </summary>
public sealed record ProjectRequest
{
    [JsonPropertyName("projectAssetId")]
    public int ProjectAssetId { get; init; }

    [JsonPropertyName("projectId")]
    public string? ProjectId { get; init; }

    /// <summary>The goal items are given for.</summary>
    [JsonPropertyName("goalAssetId")]
    public int GoalAssetId { get; init; }

    /// <summary>The step to finish; zero for the one the player is at.</summary>
    [JsonPropertyName("stepAssetId")]
    public int StepAssetId { get; init; }

    /// <summary>Only items of the stash are taken, none the player carries.</summary>
    [JsonPropertyName("stashOnly")]
    public bool StashOnly { get; init; }

    [JsonPropertyName("itemsToCommit")]
    public IReadOnlyList<CommittedItem>? ItemsToCommit { get; init; }
}

/// <summary>Items given away for a goal.</summary>
public sealed record CommittedItem(
    [property: JsonPropertyName("identity")] CommittedItemIdentity? Identity,
    [property: JsonPropertyName("amount")] long Amount);

/// <summary>Which items are given away: any of an asset, or one stack.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "discriminator")]
[JsonDerivedType(typeof(CommittedAsset), "commitItemByAssetId")]
[JsonDerivedType(typeof(CommittedStack), "commitItemByInstanceId")]
public abstract record CommittedItemIdentity;

/// <summary>Any items of an asset.</summary>
public sealed record CommittedAsset([property: JsonPropertyName("itemAssetId")] long ItemAssetId) : CommittedItemIdentity;

/// <summary>One stack, such as a weapon with its mods. Assumed after <see cref="CommittedAsset"/>.</summary>
public sealed record CommittedStack([property: JsonPropertyName("itemInstanceId")] string ItemInstanceId) : CommittedItemIdentity;

/// <summary>Response of <c>POST /v1/pioneer/projects/start</c>, <c>/commit-items</c> and <c>/complete-step</c>.</summary>
/// <param name="Changeset">What changed.</param>
/// <param name="Project">The project it was about.</param>
public sealed record ProjectChangeResponse(
    [property: JsonPropertyName("changeset")] Changeset Changeset,
    [property: JsonPropertyName("project")] PlayerProject? Project);
