using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

public sealed record QuestDescriptionTable(
    [property: JsonPropertyName("questDescriptions")] IReadOnlyList<QuestDescription> QuestDescriptions);

/// <summary>
/// The definition of a quest: who gives it, what it takes, what it gives and which quests come before it. Texts are keys into
/// the backend's quest strings (<see cref="Platform.LocalizationNamespaces.Quest"/>); the client shows a key it has no string
/// for as it is.
/// </summary>
/// <param name="GameAssetId">The quest's id.</param>
/// <param name="OwnerGameAssetId">Item asset id of the trader who gives the quest; zero for none.</param>
/// <param name="RootObjectiveGameAssetId">The node of <paramref name="QuestObjectiveNodes"/> the goal tree starts at.</param>
/// <param name="QuestObjectiveNodes">Every node of the goal tree.</param>
/// <param name="QuestEdges">The quests that must be in a state before this one opens.</param>
/// <param name="AcceptRewardPackage">What accepting the quest gives.</param>
/// <param name="CompleteRewardPackage">What completing the quest gives.</param>
public sealed record QuestDescription(
    [property: JsonPropertyName("gameAssetId")] int GameAssetId,
    [property: JsonPropertyName("ownerGameAssetId")] long OwnerGameAssetId,
    [property: JsonPropertyName("rootObjectiveGameAssetId")] int RootObjectiveGameAssetId,
    [property: JsonPropertyName("questObjectiveNodes")] IReadOnlyList<QuestObjectiveNode> QuestObjectiveNodes,
    [property: JsonPropertyName("questEdges")] IReadOnlyList<QuestEdge> QuestEdges,
    [property: JsonPropertyName("acceptRewardPackage")] QuestRewardPackage AcceptRewardPackage,
    [property: JsonPropertyName("completeRewardPackage")] QuestRewardPackage CompleteRewardPackage)
{
    /// <summary>Text key of the name.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    /// <summary>Text key of what the trader says about it.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = "";

    /// <summary>What completing the quest gives on top when its optional goals are done too; null for nothing.</summary>
    [JsonPropertyName("optionalsCompleteRewardPackage"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuestRewardPackage? OptionalsCompleteRewardPackage { get; init; }

    /// <summary>What kind of quest it is, see <see cref="QuestCadences"/>.</summary>
    [JsonPropertyName("cadence")]
    public string Cadence { get; init; } = QuestCadences.Narrative;

    /// <summary>Accepted as soon as it opens, without the player.</summary>
    [JsonPropertyName("autoAccept")]
    public bool AutoAccept { get; init; }

    /// <summary>Completed as soon as its goals are done, without the player.</summary>
    [JsonPropertyName("autoComplete")]
    public bool AutoComplete { get; init; }

    /// <summary>Left out of every quest list.</summary>
    [JsonPropertyName("hidden")]
    public bool Hidden { get; init; }

    /// <summary>Asset id of the quest's picture; zero for none.</summary>
    [JsonPropertyName("imageId")]
    public long ImageId { get; init; }

    /// <summary>Asset ids of the maps the quest is about.</summary>
    [JsonPropertyName("mapIds")]
    public IReadOnlyList<long> MapIds { get; init; } = [];

    /// <summary>Text key of the place, shown when <see cref="MapIds"/> is empty.</summary>
    [JsonPropertyName("map")]
    public string Map { get; init; } = "";

    /// <summary>The name the voice lines of the quest go by.</summary>
    [JsonPropertyName("voiceOver")]
    public string VoiceOver { get; init; } = "";

    /// <summary>Gameplay tag of the video that plays when the quest is first opened; empty for none.</summary>
    [JsonPropertyName("onOpenVideoTag")]
    public string OnOpenVideoTag { get; init; } = "";

    /// <summary>Gameplay tag of the video that plays when the quest is completed; empty for none.</summary>
    [JsonPropertyName("onClaimVideoTag")]
    public string OnClaimVideoTag { get; init; } = "";

    /// <summary>Same as <see cref="OnOpenVideoTag"/> in every known quest.</summary>
    [JsonPropertyName("videoTag")]
    public string VideoTag { get; init; } = "";

    [JsonPropertyName("toolTip")]
    public string ToolTip { get; init; } = "";

    /// <summary>The older flat form of the goals; quests with <see cref="QuestObjectiveNodes"/> have none.</summary>
    [JsonPropertyName("questObjectives")]
    public IReadOnlyList<UnknownQuestObjective> QuestObjectives { get; init; } = [];

    [JsonPropertyName("tags")]
    public IReadOnlyList<string>? Tags { get; init; }
}

/// <summary>Kinds of quests by how players get them.</summary>
public static class QuestCadences
{
    /// <summary>Feats: the player has a few of them for a day.</summary>
    public const string Daily = "DAILY";

    /// <summary>The milestones of a week of feats.</summary>
    public const string Weekly = "WEEKLY";

    /// <summary>The traders' quests, each once per player.</summary>
    public const string Narrative = "NARRATIVE";

    /// <summary>The quests of a project, which no trader gives.</summary>
    public const string Project = "PROJECT";
}

/// <summary>A quest that must be in a state before another one opens.</summary>
/// <param name="QuestGameAssetId">The quest that comes first.</param>
/// <param name="RequiredState">The state it must be in, see <see cref="QuestStatuses"/>.</param>
public sealed record QuestEdge(
    [property: JsonPropertyName("questGameAssetId")] int QuestGameAssetId,
    [property: JsonPropertyName("requiredState")] string RequiredState);

/// <summary>A node of a quest's goal tree: a goal, or a group of nodes.</summary>
/// <param name="GameAssetId">The node's id, unique over all quests.</param>
/// <param name="Kind">A goal or a kind of group, see <see cref="QuestObjectiveNodeKinds"/>.</param>
/// <param name="ChildGameAssetIds">The nodes of a group, in order; empty for a goal.</param>
public sealed record QuestObjectiveNode(
    [property: JsonPropertyName("gameAssetId")] int GameAssetId,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("childGameAssetIds")] IReadOnlyList<int> ChildGameAssetIds)
{
    /// <summary>What a goal asks for; null for a group.</summary>
    [JsonPropertyName("action"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuestObjectiveAction? Action { get; init; }

    /// <summary>Text key of its line; empty for none, which shows <see cref="Description"/>.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    /// <summary>Text key of what the menu shows with the mouse on it; empty for none.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = "";

    /// <summary>Not shown before its turn comes.</summary>
    [JsonPropertyName("hidden")]
    public bool Hidden { get; init; }

    /// <summary>The quest can be completed without it.</summary>
    [JsonPropertyName("optional")]
    public bool Optional { get; init; }

    /// <summary>Only in ARES's content, never sent: raids can't count the goal yet, so it counts as done once its turn comes.</summary>
    [JsonPropertyName("notCounted"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotCounted { get; init; }

    /// <summary>How many nodes of an <see cref="QuestObjectiveNodeKinds.NOf"/> group must be done; zero otherwise.</summary>
    [JsonPropertyName("requiredCount")]
    public int RequiredCount { get; init; }

    /// <summary>Whether a group must be done within one raid, see <see cref="QuestRoundConstraints"/>.</summary>
    [JsonPropertyName("roundConstraint")]
    public string RoundConstraint { get; init; } = QuestRoundConstraints.Unspecified;

    [JsonPropertyName("music")]
    public string Music { get; init; } = "UNSPECIFIED";

    /// <summary>The name the voice line of the goal goes by; empty for none.</summary>
    [JsonPropertyName("voiceOver")]
    public string VoiceOver { get; init; } = "";
}

/// <summary>Kinds of nodes in a quest's goal tree.</summary>
public static class QuestObjectiveNodeKinds
{
    /// <summary>A single goal with an action.</summary>
    public const string Atomic = "ATOMIC";

    /// <summary>A group that is done when all its nodes are.</summary>
    public const string AllOf = "ALL_OF";

    /// <summary>A group that is done when any of its nodes is.</summary>
    public const string AnyOf = "ANY_OF";

    /// <summary>Like <see cref="AnyOf"/>, but only the node begun first goes on.</summary>
    public const string AnyOfExclusive = "ANY_OF_EXCLUSIVE";

    /// <summary>A group whose nodes are done one after the other.</summary>
    public const string Sequence = "SEQUENCE";

    /// <summary>A group that is done when a number of its nodes are.</summary>
    public const string NOf = "N_OF";
}

/// <summary>Whether a group of goals must be done within one raid.</summary>
public static class QuestRoundConstraints
{
    /// <summary>Progress adds up over raids.</summary>
    public const string Unspecified = "UNSPECIFIED";

    /// <summary>All of it in one raid.</summary>
    public const string InOneRound = "IN_ONE_ROUND";
}

/// <summary>What a goal asks for.</summary>
/// <param name="Type">What to do, see <see cref="QuestActionTypes"/>.</param>
/// <param name="Amount">How often, or how much.</param>
/// <param name="MapIds">Asset ids of the maps it counts on; empty for every map.</param>
/// <param name="Parameters">What to do it with, where and how, by name.</param>
public sealed record QuestObjectiveAction(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("amount")] int Amount,
    [property: JsonPropertyName("mapIds")] IReadOnlyList<long> MapIds,
    [property: JsonPropertyName("parameters")] IReadOnlyList<QuestObjectiveParameter> Parameters);

/// <summary>A named parameter of a goal: an asset id, a number or <c>true</c>/<c>false</c>, always as text.</summary>
public sealed record QuestObjectiveParameter(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("value")] string Value);

/// <summary>The actions goals of the traders' quests, of feats, of projects and of Trials ask for.</summary>
public static class QuestActionTypes
{
    public const string Damage = "Damage";

    /// <summary>Hitting enemies so many times, whatever the damage.</summary>
    public const string DamageInstance = "DamageInstance";

    /// <summary>Damaging enemies while standing on an ARC.</summary>
    public const string DamageWhileStandingOnArc = "DamageWhileStandingOnArc";

    /// <summary>Handing over items, which completing the quest takes. The backend counts what the player owns.</summary>
    public const string Deliver = "Deliver";

    public const string DestroyConstructablePart = "DestroyConstructablePart";

    /// <summary>Getting out of raids.</summary>
    public const string Extract = "Extract";

    public const string HealInstance = "HealInstance";

    public const string Interact = "Interact";

    public const string KillEnemy = "KillEnemy";

    /// <summary>The most damage done with a single one of a thrown item.</summary>
    public const string MaxDamage = "MaxDamage";

    /// <summary>Destroying several enemies with one thrown item.</summary>
    public const string MultiKill = "MultiKill";

    /// <summary>Owning items, which the player keeps. The backend counts what the player owns.</summary>
    public const string Obtain = "Obtain";

    public const string Photo = "Photo";

    public const string Ping = "Ping";

    /// <summary>Taking damage from an ARC or the surroundings.</summary>
    public const string ReceiveDamage = "ReceiveDamage";

    public const string VisitPoi = "VisitPOI";
}

/// <summary>Items a quest gives.</summary>
/// <param name="RewardedItems">What the player gets; experience is an item too.</param>
public sealed record QuestRewardPackage(
    [property: JsonPropertyName("rewardedItems")] IReadOnlyList<OfferRewardedItem>? RewardedItems)
{
    [JsonPropertyName("randomRewards")]
    public QuestRandomRewards RandomRewards { get; init; } = new(0, null);

    /// <summary>What the menu shows instead of <see cref="RewardedItems"/>; null for the same.</summary>
    [JsonPropertyName("displayItems")]
    public IReadOnlyList<OfferRewardedItem>? DisplayItems { get; init; }
}

/// <summary>The random part of a reward: the stars of Trials and the offer for Expedition Rewards have one, and no trader's quest.</summary>
public sealed record QuestRandomRewards(
    [property: JsonPropertyName("maxAmount")] int MaxAmount,
    [property: JsonPropertyName("pools")] IReadOnlyList<RewardPool>? Pools);

/// <summary>Items of which a reward gives some at random.</summary>
/// <param name="Amount">How many of them it draws.</param>
/// <param name="Items">What it draws from.</param>
public sealed record RewardPool(
    [property: JsonPropertyName("amount")] int Amount,
    [property: JsonPropertyName("items")] IReadOnlyList<RewardPoolItem> Items);

/// <summary>An item a reward may give.</summary>
/// <param name="GameAssetId">The item.</param>
/// <param name="Amount">How many of it.</param>
/// <param name="Durability">Its durability.</param>
/// <param name="Weight">How often it is drawn, against the weights of the others.</param>
public sealed record RewardPoolItem(
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("durability")] double Durability,
    [property: JsonPropertyName("weight")] double Weight);
